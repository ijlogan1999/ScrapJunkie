using System;
using System.Collections.Generic;
using System.Reflection;

namespace ScrapCircuit.Sim
{
    public enum Guard { Mid, Low, High, Unblockable }
    public enum MoveKind { Normal, Special, Super, Throw, Util }
    public enum ActorKind { Projectile, Arc, Mine, Drone, Turret, Wave, Echo, Explosion, Beam }
    public enum EffectType { Vel, Spawn, Teleport, Drone, Event }
    public enum TeleportMode { Rel, Dir, Behind }
    public enum DroneCmd { Deploy, Attack, Recall, Swap }

    /// <summary>Move slots every robot can have. The Air* lookups use the "_air" suffixed move if present.</summary>
    public enum Slot
    {
        S5L, S5M, S5H, S2L, S2M, S2H, JL, JM, JH, Throw, Sp1, Sp2, Sp3, Sp4, Super,
        Parry, Emp, Grapple, Stomp, Turret, Chain4, Count
    }

    public enum Upgrade
    {
        RocketBoosters, GrappleClaw, EmpBurst, ShockwaveStomp, Turret,
        ChainLink, LauncherMod, WallSplat, CancelCircuit, EchoStrike,
        Overclock, RicochetCore, MagnetArms, BerserkerPlating, SelfDestruct, Count
    }

    /// <summary>What a hit does. Shared by move hitboxes and actors.</summary>
    public struct HitInfo
    {
        public int Damage, Hitstun, Blockstun, Pushback, PushbackBlock;
        public Guard Guard;
        public int Level;            // 0 light, 1 medium, 2 heavy, 3 special, 4 super
        public bool Launch, Knockdown, WallBounce, Nullify;
        public int LaunchVx, LaunchVy, Juggle, PullTo, Chip;
    }

    public sealed class HitboxDef
    {
        public int From, To, X, Y, W, H, Group;
        public HitInfo Hit;
    }

    public sealed class EffectDef
    {
        public int Frame;
        public EffectType Type;
        public int A, B, C;          // Vel: vx, vy. Spawn: x, y. Teleport: dist. Drone: x. Event: name index.
        public int Actor = -1;
        public string ActorName;
        public TeleportMode Mode;
        public DroneCmd Cmd;
    }

    public sealed class MotionDef { public int From, To, Vx; }

    public sealed class ThrowDef
    {
        public int Range = 1000, HitFrame = 20, Recovery = 20;
        public bool Techable = true;
    }

    public sealed class MoveDef
    {
        public int Index;
        public string Id, SlotName, Name, Desc, Anim;
        public MoveKind Kind;
        public int Level, Startup, Active, Recovery, Total, FirstActive, LastActive;
        public HitInfo Hit;
        public HitboxDef[] Hitboxes = new HitboxDef[0];
        public EffectDef[] Effects = new EffectDef[0];
        public MotionDef[] Motions = new MotionDef[0];
        public ThrowDef Throw;
        public bool AirOk, GroundOk = true, Crouch, Feint;
        public bool CancelChain, CancelSpecial, CancelSuper;
        public int LandRecovery, MeterCost, MeterGain, SuperFreeze;
        public int ArmorFrom, ArmorTo, ArmorHits;
        public int InvulnFrom, InvulnTo, ProjInvulnFrom, ProjInvulnTo;
        public int ParryFrom, ParryTo, CounterFrom, CounterTo, CounterMove = -1;
        public string CounterMoveName;
        public bool IsCrouchHeavy, IsStandHeavy, IsChain4;
        /// <summary>A part move: the command normal a body slot grants (arms forward+H, legs forward+M, head back+H, torso back+M).</summary>
        public bool IsCommand;

        public bool HasHit { get { return Hitboxes.Length > 0 || Throw != null; } }
        /// <summary>The move used when this slot is pressed in the air (itself when airOk), or -1.</summary>
        public int AirVersion = -1;
        /// <summary>For special cards: slot name (e.g. "sp1") of another special of the same kit that must be owned first.</summary>
        public string Requires;
        /// <summary>For a kit special: the body slot of the part that carries it ("head", "arms", "chest", "legs").</summary>
        public string Part;
        /// <summary>Frame advantage for the attacker if the first hitbox hits (positive = attacker acts first).</summary>
        public int AdvantageOnHit { get { return Hit.Hitstun - (Active - 1) - Recovery; } }
        public int AdvantageOnBlock { get { return Hit.Blockstun - (Active - 1) - Recovery; } }
    }

    public sealed class ActorDef
    {
        public int Index;
        public string Id, Visual;
        public ActorKind Kind;
        public int Vx, Vy, Gravity, Life = 120, Startup, Active = 2;
        public int BoxX, BoxY, BoxW, BoxH;
        public bool HasHit;
        public HitInfo Hit;
        public int Hits = 1, HitInterval = 8, Max, Hp;
        public bool Replace;
        public int HurtX, HurtY, HurtW, HurtH;
        public int TriggerRange, ArmTime, Fuse = 8;
        public int FireInterval, FireActor = -1, ExplodeActor = -1, Speed, AttackFrames = 30, Rebuild = 300, HoverY = 1400;
        public string FireActorName, ExplodeActorName;
        public bool AimAtTarget;
    }

    public sealed class UpgradeDef
    {
        public Upgrade Id;
        public string Key, Name, Desc, Downside, Icon, Category, Input;
    }

    /// <summary>The four places a body part can be installed. One part per slot.</summary>
    public static class BodySlot
    {
        public const int Head = 0, Arms = 1, Chest = 2, Legs = 3, Count = 4;
        public static readonly string[] Names = { "head", "arms", "chest", "legs" };
        public static int Parse(string s) { for (int i = 0; i < Count; i++) if (Names[i] == s) return i; return -1; }
    }

    /// <summary>
    /// Stats a body part changes, as permille offsets that add up over the installed parts.
    /// Speed: walk, dash, air dash and jump drift. Power: damage dealt. Armor: damage taken (positive = less).
    /// Weight: how far hits shove and launch you (positive = less). Charge: meter gain.
    /// </summary>
    public static class Stat
    {
        public const int Speed = 0, Power = 1, Armor = 2, Weight = 3, Charge = 4, Count = 5;
        public static readonly string[] Names = { "speed", "power", "armor", "weight", "charge" };
        public const int Limit = 400;
    }

    /// <summary>An upgrade path (archetype). Its kit is a robot data file whose specials and super the path grants.</summary>
    public sealed class PathDef
    {
        /// <summary>Super is the start segment this type's torso grants; SuperMid (arms) and SuperEnd (legs) follow.</summary>
        public int Index, Kit = -1, Super = -1, SuperMid = -1, SuperEnd = -1;
        /// <summary>The command normal each body slot of this type grants, indexed by BodySlot.</summary>
        public int[] PartMoves = { -1, -1, -1, -1 };
        public string Id, Name, Desc, KitId;
        /// <summary>What each part of this path adds to the stats (indexed by Stat).</summary>
        public int[] Stats = new int[Stat.Count];
    }

    /// <summary>One card in the pool. Ids 0..14 are the Upgrade enum; 100 + path * 4 + (n - 1) is special n of a path.</summary>
    public sealed class CardDef
    {
        public int Id, Path = -1, Move = -1, Requires = -1;
        /// <summary>Which body slot this part goes in (BodySlot).</summary>
        public int Body;
        /// <summary>Stat offsets this part adds (indexed by Stat). Its path's values unless the data overrides them.</summary>
        public int[] Stats = new int[Stat.Count];
        public bool IsSpecial;
        public Upgrade Upgrade;
        public string Name, Desc, Downside, Category, Input;
    }

    public sealed class RobotDef
    {
        public int Index;
        public string Id, Name, Role;
        public int Health = 1000, WalkF = 55, WalkB = 42, JumpVy = 190, JumpVx = 62, Gravity = 8;
        public int DashFFrames = 16, DashFSpeed = 140, DashBFrames = 18, DashBSpeed = 120;
        public int AirDashFrames = 12, AirDashSpeed = 150;
        public int BodyHalf = 380, StandW = 760, StandH = 1900, CrouchW = 800, CrouchH = 1200, AirW = 760, AirH = 1500;
        /// <summary>CPU style hints: preferred distance (mm), aggression and zoning tendency (permille).</summary>
        public int AiRange = 1800, AiAggro = 600, AiZone = 0;
        public int[] Slots = new int[(int)Slot.Count];
        public int[] AirSlots = new int[(int)Slot.Count];
        public int DroneActor = -1;
        /// <summary>This robot's own special n (1..4): the ground move, or the air move when it is air-only. -1 if none.</summary>
        public int[] SpecialMove = { -1, -1, -1, -1, -1 };
        /// <summary>The robot's own middle and end super segments (its "super" slot is the start), or -1.</summary>
        public int SuperMid = -1, SuperEnd = -1;
        public int[] PartMoves = { -1, -1, -1, -1 };
        public Dictionary<string, int> MoveByName = new Dictionary<string, int>();

        public int MoveIndex(Slot s) { return Slots[(int)s]; }
        public bool HasSpecial(int n) { return n >= 1 && n <= 4 && Slots[(int)Slot.Sp1 + n - 1] >= 0; }
    }

    /// <summary>Global tuning. Any public int / int[] field can be overridden from universal.json "tuning".</summary>
    public sealed class Tuning
    {
        public int StageHalf = 7000, StartX = 1500, MaxSeparation = 9500;
        public int ChordWindow = 3, BufferFrames = 6, KaraFrames = 3, CancelWindow = 12, DoubleTapWindow = 10;
        public int PreJumpFrames = 4, LandFrames = 3, BackDashInvuln = 6, AirDashActFrame = 6;
        public int[] Hitstop = { 6, 9, 12, 12, 16 };
        public int[] Scaling = { 1000, 1000, 800, 700, 600, 500, 400, 300, 200, 100 };
        public int SuperMinScale = 400, ChipPermille = 120;
        public int JuggleLimit = 8, DefaultJuggle = 2, HitstunDecayStart = 5, MinHitstun = 4;
        public int AirHitVx = 40, AirHitVy = 90, KnockdownVx = 30, KnockdownVy = 60;
        public int KnockdownFrames = 30, GetupFrames = 12, ThrowProtect = 6;
        public int TechWindow = 7, TechBuffer = 8, TechRecover = 20, TechPush = 60;
        public int ParryMeter = 150, ParryRecover = 4, ParryStun = 26, ParryHitstop = 10;
        /// <summary>Super chain: frames after a segment's last active frame when the next one starts, and how far
        /// in front of a hit opponent the attacker is placed for it.</summary>
        public int SuperLinkFrames = 3, SuperTrackDist = 650;
        public int MeterMax = 1000, MeterHitAtk = 900, MeterBlockAtk = 300, MeterHitVic = 600;
        public int RoundSeconds = 99, RoundsToWin = 5, MaxUpgrades = 4;
        public int IntroFrames = 90, KoFrames = 150, KoSlowFrames = 60, RoundEndFrames = 90, CardFrames = 900, CardGrace = 20;
        public int Friction = 850, WallSplatRange = 1500, WallSplatVx = 15, WallSplatVy = 170;
        public int OverclockPeriod = 4, OverclockDamage = 1200, MagnetPull = 600, EchoDelayDamage = 500;
        public int CarryHealthFloor = 400, LauncherVx = 10, LauncherVy = 170, ComboPullSpeed = 70, ComboPullMargin = 200;

        public void Apply(JsonValue j)
        {
            if (j == null || j.Keys == null) return;
            foreach (var key in j.Keys)
            {
                FieldInfo fi = typeof(Tuning).GetField(key);
                if (fi == null) throw new FormatException("Unknown tuning key: " + key);
                if (fi.FieldType == typeof(int)) fi.SetValue(this, j.Int(key));
                else
                {
                    var arr = j.Arr(key); var a = new int[arr.Count];
                    for (int i = 0; i < a.Length; i++) a[i] = arr[i].AsInt;
                    fi.SetValue(this, a);
                }
            }
        }
    }

    /// <summary>All static game data, loaded from JSON text. Immutable after Load.</summary>
    public sealed class GameData
    {
        public readonly List<RobotDef> Robots = new List<RobotDef>();
        public readonly List<MoveDef> Moves = new List<MoveDef>();
        public readonly List<ActorDef> Actors = new List<ActorDef>();
        public readonly UpgradeDef[] Upgrades = new UpgradeDef[(int)Upgrade.Count];
        public readonly List<string> EventNames = new List<string>();
        public readonly List<PathDef> Paths = new List<PathDef>();
        public readonly List<CardDef> Cards = new List<CardDef>();
        readonly Dictionary<int, CardDef> cardById = new Dictionary<int, CardDef>();
        public const int SpecialCardBase = 100;
        /// <summary>The drone used by "deploy" effects when the fighter's own robot defines none.</summary>
        public int DefaultDrone = -1;

        public CardDef Card(int id) { CardDef c; return cardById.TryGetValue(id, out c) ? c : null; }
        public static bool IsSpecialCard(int id) { return id >= SpecialCardBase; }
        public static int SpecialCardId(int path, int n) { return SpecialCardBase + path * 4 + (n - 1); }
        /// <summary>A path's core: its chest part, the kind of part offered as the first pick. -1 if it has none.</summary>
        public int CoreCard(int path)
        {
            for (int i = 0; i < Cards.Count; i++) if (Cards[i].IsSpecial && Cards[i].Path == path && Cards[i].Body == BodySlot.Chest) return Cards[i].Id;
            return -1;
        }
        public int PathIndex(string id) { for (int i = 0; i < Paths.Count; i++) if (Paths[i].Id == id) return i; return -1; }
        public readonly Tuning T = new Tuning();
        public int EchoActor = -1, SelfDestructActor = -1;

        readonly Dictionary<string, int> moveIds = new Dictionary<string, int>();
        readonly Dictionary<string, int> actorIds = new Dictionary<string, int>();

        public static readonly string[] SlotNames =
        {
            "5L", "5M", "5H", "2L", "2M", "2H", "jL", "jM", "jH", "throw", "sp1", "sp2", "sp3", "sp4", "super",
            "parry", "emp", "grapple", "stomp", "turret", "chain4"
        };

        /// <param name="universalJson">universal.json text</param>
        /// <param name="robotJsons">one JSON text per robot, in roster order</param>
        /// <summary>Hash of all the data text (white space ignored). Two players can only play online when it matches.</summary>
        public uint Fingerprint;

        static uint Hash(uint h, string text)
        {
            unchecked
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == ' ' || c == '\n' || c == '\r' || c == '\t') continue;
                    h = (h ^ c) * 16777619u;
                }
                return h;
            }
        }

        public static GameData Load(string universalJson, IEnumerable<string> robotJsons)
        {
            var d = new GameData();
            var robotList = new List<string>(robotJsons);
            robotJsons = robotList;
            d.Fingerprint = Hash(2166136261u, universalJson);
            foreach (string rj in robotList) d.Fingerprint = Hash(d.Fingerprint, rj);
            var u = JsonValue.Parse(universalJson);
            d.T.Apply(u["tuning"]);
            d.LoadActors(u["actors"], "u");
            d.LoadMoves(u["moves"], "u", null);
            foreach (var ju in u.Arr("upgrades"))
            {
                Upgrade id = (Upgrade)Enum.Parse(typeof(Upgrade), ju.Str("id"));
                d.Upgrades[(int)id] = new UpgradeDef
                {
                    Id = id, Key = ju.Str("id"), Name = ju.Str("name"), Desc = ju.Str("desc"), Downside = ju.Str("downside", ""),
                    Icon = ju.Str("icon", ju.Str("id")), Category = ju.Str("category", ""), Input = ju.Str("input", "")
                };
            }
            for (int i = 0; i < d.Upgrades.Length; i++)
                if (d.Upgrades[i] == null) throw new FormatException("universal.json is missing upgrade " + (Upgrade)i);

            foreach (var text in robotJsons)
            {
                var j = JsonValue.Parse(text);
                var r = new RobotDef { Index = d.Robots.Count, Id = j.Str("id"), Name = j.Str("name", j.Str("id")), Role = j.Str("role", "") };
                foreach (var fi in typeof(RobotDef).GetFields())
                {
                    if (fi.FieldType != typeof(int) || fi.Name == "Index" || fi.Name == "DroneActor") continue;
                    string key = char.ToLowerInvariant(fi.Name[0]) + fi.Name.Substring(1);
                    if (j.Has(key)) fi.SetValue(r, j.Int(key));
                }
                d.LoadActors(j["actors"], r.Id);
                d.LoadMoves(j["moves"], r.Id, r);
                for (int s = 0; s < (int)Slot.Count; s++)
                {
                    r.Slots[s] = d.FindMove(r.Id, SlotNames[s]);
                    r.AirSlots[s] = d.FindMove(r.Id, SlotNames[s] + "_air");
                    if (r.AirSlots[s] < 0 && r.Slots[s] >= 0 && d.Moves[r.Slots[s]].AirOk) r.AirSlots[s] = r.Slots[s];
                    int own = d.FindMove(r.Id, SlotNames[s]);
                    if (own >= 0) d.Moves[own].AirVersion = r.AirSlots[s];
                    if (r.Slots[s] >= 0 && !d.Moves[r.Slots[s]].GroundOk) r.Slots[s] = -1;
                    if (s >= (int)Slot.Sp1 && s <= (int)Slot.Sp4)
                    {
                        int own2;
                        if (!d.moveIds.TryGetValue(r.Id + "." + SlotNames[s], out own2) && !d.moveIds.TryGetValue(r.Id + "." + SlotNames[s] + "_air", out own2)) own2 = -1;
                        r.SpecialMove[s - (int)Slot.Sp1 + 1] = own2;
                    }
                }
                if (j.Has("drone")) r.DroneActor = d.FindActor(r.Id, j.Str("drone"));
                if (r.DroneActor >= 0 && d.DefaultDrone < 0) d.DefaultDrone = r.DroneActor;
                d.Robots.Add(r);
            }
            d.Link();
            d.BuildCards(u);
            return d;
        }

        /// <summary>Move keys of the part moves, indexed by BodySlot (head, arms, chest, legs).</summary>
        public static readonly string[] PartMoveKeys = { "part_head", "part_arms", "part_chest", "part_legs" };

        void BuildCards(JsonValue u)
        {
            foreach (RobotDef r in Robots)
            {
                int i;
                r.SuperMid = moveIds.TryGetValue(r.Id + ".super_mid", out i) ? i : -1;
                r.SuperEnd = moveIds.TryGetValue(r.Id + ".super_end", out i) ? i : -1;
                for (int b = 0; b < 4; b++) r.PartMoves[b] = moveIds.TryGetValue(r.Id + "." + PartMoveKeys[b], out i) ? i : -1;
            }
            if (u.Has("paths"))
                foreach (var jp in u.Arr("paths"))
                {
                    var p = new PathDef { Index = Paths.Count, Id = jp.Str("id"), Name = jp.Str("name", jp.Str("id")), Desc = jp.Str("desc", ""), KitId = jp.Str("kit", "") };
                    p.Kit = RobotIndex(p.KitId);
                    if (p.Kit >= 0)
                    {
                        // A kit's super segments are its seg_start / seg_mid / seg_end moves.
                        p.Super = FindMove(p.KitId, "seg_start");
                        if (p.Super < 0) p.Super = FindMove(p.KitId, "super");
                        p.SuperMid = FindMove(p.KitId, "seg_mid");
                        p.SuperEnd = FindMove(p.KitId, "seg_end");
                        for (int b = 0; b < 4; b++) p.PartMoves[b] = FindMove(p.KitId, PartMoveKeys[b]);
                    }
                    if (jp.Has("stats")) ReadStats(jp["stats"], p.Stats);
                    Paths.Add(p);
                }
            var paths = new Dictionary<string, string>();
            var upJson = new Dictionary<string, JsonValue>();
            foreach (var ju in u.Arr("upgrades")) { paths[ju.Str("id")] = ju.Str("path", ""); upJson[ju.Str("id")] = ju; }
            for (int i = 0; i < Upgrades.Length; i++)
            {
                UpgradeDef d = Upgrades[i];
                var c = new CardDef { Id = i, Upgrade = d.Id, Path = PathIndex(paths[d.Key]), Name = d.Name, Desc = d.Desc, Downside = d.Downside, Category = d.Category, Input = d.Input };
                JsonValue ju = upJson[d.Key];
                c.Body = BodySlot.Parse(ju.Str("part", ""));
                if (c.Body < 0) throw new Exception("upgrade " + d.Key + " needs a \"part\": head, arms, chest or legs");
                if (c.Path >= 0) Array.Copy(Paths[c.Path].Stats, c.Stats, Stat.Count);
                if (ju.Has("stats")) ReadStats(ju["stats"], c.Stats);
                Add(c);
            }
            for (int p = 0; p < Paths.Count; p++)
            {
                if (Paths[p].Kit < 0) continue;
                RobotDef kit = Robots[Paths[p].Kit];
                for (int n = 1; n <= 4; n++)
                {
                    int mv = kit.SpecialMove[n];
                    if (mv < 0) continue;
                    MoveDef m = Moves[mv];
                    var c = new CardDef { Id = SpecialCardId(p, n), Path = p, IsSpecial = true, Move = mv, Name = m.Name, Desc = m.Desc, Downside = "", Category = "special", Input = "" };
                    // Without a "part" in the data the four specials take head, arms, chest, legs in order.
                    c.Body = m.Part != null ? BodySlot.Parse(m.Part) : (n - 1) % BodySlot.Count;
                    if (c.Body < 0) throw new Exception(kit.Id + " special " + n + ": unknown part \"" + m.Part + "\"");
                    Array.Copy(Paths[p].Stats, c.Stats, Stat.Count);
                    if (m.Requires != null)
                        for (int k = 1; k <= 4; k++) if (SlotNames[(int)Slot.Sp1 + k - 1] == m.Requires) c.Requires = SpecialCardId(p, k);
                    Add(c);
                }
            }
        }

        void Add(CardDef c) { Cards.Add(c); cardById[c.Id] = c; }

        static void ReadStats(JsonValue j, int[] stats)
        {
            for (int i = 0; i < Stat.Count; i++) if (j.Has(Stat.Names[i])) stats[i] = j.Int(Stat.Names[i]);
        }

        public int RobotIndex(string id)
        {
            for (int i = 0; i < Robots.Count; i++) if (Robots[i].Id == id) return i;
            return -1;
        }

        /// <summary>Finds "owner.name", falling back to the universal "u.name". Returns -1 if missing.</summary>
        public int FindMove(string owner, string name)
        {
            int i;
            if (moveIds.TryGetValue(owner + "." + name, out i)) return i;
            return moveIds.TryGetValue("u." + name, out i) ? i : -1;
        }

        public int FindActor(string owner, string name)
        {
            int i;
            if (actorIds.TryGetValue(owner + "." + name, out i)) return i;
            return actorIds.TryGetValue("u." + name, out i) ? i : -1;
        }

        public int EventIndex(string name)
        {
            int i = EventNames.IndexOf(name);
            if (i < 0) { i = EventNames.Count; EventNames.Add(name); }
            return i;
        }

        void Link()
        {
            foreach (var m in Moves)
            {
                string owner = m.Id.Substring(0, m.Id.IndexOf('.'));
                foreach (var e in m.Effects)
                    if (e.ActorName != null)
                    {
                        e.Actor = FindActor(owner, e.ActorName);
                        if (e.Actor < 0) throw new FormatException(m.Id + ": unknown actor " + e.ActorName);
                    }
                if (m.CounterMoveName != null)
                {
                    m.CounterMove = FindMove(owner, m.CounterMoveName);
                    if (m.CounterMove < 0) throw new FormatException(m.Id + ": unknown counter move " + m.CounterMoveName);
                }
            }
            foreach (var a in Actors)
            {
                string owner = a.Id.Substring(0, a.Id.IndexOf('.'));
                if (a.FireActorName != null) a.FireActor = Need(FindActor(owner, a.FireActorName), a.Id, a.FireActorName);
                if (a.ExplodeActorName != null) a.ExplodeActor = Need(FindActor(owner, a.ExplodeActorName), a.Id, a.ExplodeActorName);
            }
            EchoActor = FindActor("u", "echo");
            SelfDestructActor = FindActor("u", "selfdestruct");
        }

        static int Need(int idx, string owner, string name)
        {
            if (idx < 0) throw new FormatException(owner + ": unknown actor " + name);
            return idx;
        }

        void LoadActors(JsonValue j, string owner)
        {
            if (j == null) return;
            foreach (var key in j.Keys)
            {
                var ja = j[key];
                var a = new ActorDef { Index = Actors.Count, Id = owner + "." + key, Visual = ja.Str("visual", key) };
                a.Kind = (ActorKind)Enum.Parse(typeof(ActorKind), ja.Str("kind", "projectile"), true);
                a.Vx = ja.Int("vx"); a.Vy = ja.Int("vy"); a.Gravity = ja.Int("gravity");
                a.Life = ja.Int("life", a.Life); a.Startup = ja.Int("startup"); a.Active = ja.Int("active", a.Active);
                var box = ja["hitbox"];
                if (box != null) { a.HasHit = true; a.BoxX = box.At(0); a.BoxY = box.At(1); a.BoxW = box.At(2); a.BoxH = box.At(3); }
                HitInfo baseHit = new HitInfo { Level = 3, Juggle = T.DefaultJuggle, Chip = T.ChipPermille };
                a.Hit = ParseHit(ja, baseHit);
                a.Hits = ja.Int("hits", 1); a.HitInterval = ja.Int("hitInterval", a.HitInterval);
                a.Max = ja.Int("max"); a.Hp = ja.Int("hp");
                a.Replace = ja.Bool("replace", a.Kind == ActorKind.Mine || a.Kind == ActorKind.Turret);
                var hurt = ja["hurtbox"];
                if (hurt != null) { a.HurtX = hurt.At(0); a.HurtY = hurt.At(1); a.HurtW = hurt.At(2); a.HurtH = hurt.At(3); }
                a.TriggerRange = ja.Int("triggerRange"); a.ArmTime = ja.Int("armTime"); a.Fuse = ja.Int("fuse", a.Fuse);
                a.FireInterval = ja.Int("fireInterval"); a.FireActorName = ja.Str("fireActor"); a.ExplodeActorName = ja.Str("explodeActor");
                a.Speed = ja.Int("speed"); a.AttackFrames = ja.Int("attackFrames", a.AttackFrames); a.Rebuild = ja.Int("rebuild", a.Rebuild);
                a.AimAtTarget = ja.Bool("aim"); a.HoverY = ja.Int("hoverY", a.HoverY);
                actorIds[a.Id] = a.Index;
                Actors.Add(a);
            }
        }

        void LoadMoves(JsonValue j, string owner, RobotDef robot)
        {
            if (j == null) return;
            foreach (var key in j.Keys)
            {
                var m = ParseMove(j[key], key, owner);
                m.Index = Moves.Count;
                moveIds[m.Id] = m.Index;
                Moves.Add(m);
                if (robot != null) robot.MoveByName[key] = m.Index;
            }
        }

        MoveDef ParseMove(JsonValue j, string slot, string owner)
        {
            var m = new MoveDef { Id = owner + "." + slot, SlotName = slot };
            string baseSlot = slot.EndsWith("_air") ? slot.Substring(0, slot.Length - 4) : slot;
            bool isNormal = baseSlot.Length == 2 && (baseSlot[0] == '5' || baseSlot[0] == '2' || baseSlot[0] == 'j');
            string kind = j.Str("kind");
            if (kind != null) m.Kind = (MoveKind)Enum.Parse(typeof(MoveKind), kind, true);
            else if (isNormal || baseSlot == "chain4" || baseSlot.StartsWith("part_")) m.Kind = MoveKind.Normal;
            else if (baseSlot.StartsWith("sp") || baseSlot == "emp" || baseSlot == "grapple" || baseSlot == "stomp") m.Kind = MoveKind.Special;
            else if (baseSlot == "super" || baseSlot.StartsWith("super_") || baseSlot.StartsWith("seg_")) m.Kind = MoveKind.Super;
            else if (j.Has("throw")) m.Kind = MoveKind.Throw;
            else m.Kind = MoveKind.Util;

            int defLevel = m.Kind == MoveKind.Super ? 4 : m.Kind == MoveKind.Normal ? (baseSlot.EndsWith("L") ? 0 : baseSlot.EndsWith("M") ? 1 : 2) : 3;
            m.Level = j.Int("level", defLevel);
            m.Name = j.Str("name", slot); m.Desc = j.Str("desc", ""); m.Anim = j.Str("anim", slot);
            m.Startup = j.Int("startup"); m.Active = j.Int("active", 1); m.Recovery = j.Int("recovery");
            m.Total = m.Startup + m.Active + m.Recovery;
            m.FirstActive = m.Startup + 1; m.LastActive = m.Startup + m.Active;
            m.IsCommand = baseSlot.StartsWith("part_");
            m.IsCrouchHeavy = baseSlot == "2H"; m.IsStandHeavy = baseSlot == "5H"; m.IsChain4 = baseSlot == "chain4";

            bool air = slot.EndsWith("_air") || (isNormal && baseSlot[0] == 'j');
            m.AirOk = j.Bool("airOk", air);
            m.GroundOk = j.Bool("groundOk", !air);
            m.Crouch = j.Bool("crouch", isNormal && baseSlot[0] == '2');
            m.Feint = j.Bool("feint");
            m.CancelChain = j.Bool("cancelChain", m.Kind == MoveKind.Normal);
            m.CancelSpecial = j.Bool("cancelSpecial", m.Kind == MoveKind.Normal);
            m.CancelSuper = j.Bool("cancelSuper", m.Kind == MoveKind.Normal || m.Kind == MoveKind.Special);
            m.LandRecovery = j.Int("landRecovery", air ? T.LandFrames : 8);
            // Only the first segment of a super costs meter and freezes the screen; middles and ends follow for free.
            bool follow = baseSlot.EndsWith("_mid") || baseSlot.EndsWith("_end");
            m.MeterCost = j.Int("meterCost", m.Kind == MoveKind.Super && !follow ? T.MeterMax : 0);
            m.MeterGain = j.Int("meterGain", m.Kind == MoveKind.Special ? 20 : 0);
            m.SuperFreeze = j.Int("superFreeze", m.Kind == MoveKind.Super && !follow ? 40 : 0);

            var arm = j["armor"]; if (arm != null) { m.ArmorFrom = arm.At(0); m.ArmorTo = arm.At(1); m.ArmorHits = arm.At(2, 1); }
            var inv = j["invuln"]; if (inv != null) { m.InvulnFrom = inv.At(0); m.InvulnTo = inv.At(1); }
            var pinv = j["projInvuln"]; if (pinv != null) { m.ProjInvulnFrom = pinv.At(0); m.ProjInvulnTo = pinv.At(1); }
            var par = j["parry"]; if (par != null) { m.ParryFrom = par.At(0); m.ParryTo = par.At(1); }
            var ctr = j["counter"];
            m.Requires = j.Has("requires") ? j.Str("requires") : null;
            m.Part = j.Has("part") ? j.Str("part") : null;
            if (ctr != null) { m.CounterFrom = ctr["frames"].At(0); m.CounterTo = ctr["frames"].At(1); m.CounterMoveName = ctr.Str("move"); }
            var th = j["throw"];
            if (th != null)
                m.Throw = new ThrowDef { Range = th.Int("range", 1000), HitFrame = th.Int("hitFrame", 20), Recovery = th.Int("recovery", 20), Techable = th.Bool("techable", true) };

            HitInfo baseHit = new HitInfo
            {
                Level = m.Level, Juggle = T.DefaultJuggle,
                Guard = air && m.Kind == MoveKind.Normal ? Guard.High : Guard.Mid,
                Chip = m.Kind == MoveKind.Special || m.Kind == MoveKind.Super ? T.ChipPermille : 0
            };
            m.Hit = ParseHit(j, baseHit);

            var boxes = new List<HitboxDef>();
            if (j.Has("hitboxes"))
            {
                int n = 0;
                foreach (var jb in j.Arr("hitboxes"))
                {
                    var fr = jb["frames"]; var bx = jb["box"];
                    var hb = new HitboxDef
                    {
                        From = fr != null ? fr.At(0) : m.FirstActive, To = fr != null ? fr.At(1) : m.LastActive,
                        X = bx.At(0), Y = bx.At(1), W = bx.At(2), H = bx.At(3), Group = jb.Int("group", n), Hit = ParseHit(jb, m.Hit)
                    };
                    if (hb.Group < 0 || hb.Group > 30) throw new FormatException(m.Id + ": hit group out of range");
                    boxes.Add(hb); n++;
                }
            }
            else if (j.Has("hitbox"))
            {
                var bx = j["hitbox"];
                boxes.Add(new HitboxDef { From = m.FirstActive, To = m.LastActive, X = bx.At(0), Y = bx.At(1), W = bx.At(2), H = bx.At(3), Hit = m.Hit });
            }
            m.Hitboxes = boxes.ToArray();

            var effects = new List<EffectDef>();
            foreach (var je in j.Arr("effects"))
            {
                var e = new EffectDef { Frame = je.Int("frame", 1) };
                if (je.Has("vel")) { e.Type = EffectType.Vel; e.A = je["vel"].At(0); e.B = je["vel"].At(1); }
                else if (je.Has("spawn")) { e.Type = EffectType.Spawn; e.ActorName = je.Str("spawn"); e.A = je.Int("x"); e.B = je.Int("y"); }
                else if (je.Has("teleport"))
                {
                    e.Type = EffectType.Teleport; e.A = je.Int("dist");
                    e.Mode = (TeleportMode)Enum.Parse(typeof(TeleportMode), je.Str("teleport"), true);
                }
                else if (je.Has("drone"))
                {
                    e.Type = EffectType.Drone; e.A = je.Int("x", 1200); e.B = je.Int("y", 1400);
                    e.Cmd = (DroneCmd)Enum.Parse(typeof(DroneCmd), je.Str("drone"), true);
                }
                else if (je.Has("event")) { e.Type = EffectType.Event; e.A = EventIndex(je.Str("event")); }
                else throw new FormatException(m.Id + ": unknown effect");
                effects.Add(e);
            }
            m.Effects = effects.ToArray();

            var motions = new List<MotionDef>();
            foreach (var jm in j.Arr("motion"))
                motions.Add(new MotionDef { From = jm["frames"].At(0), To = jm["frames"].At(1), Vx = jm.Int("vx") });
            m.Motions = motions.ToArray();
            return m;
        }

        static HitInfo ParseHit(JsonValue j, HitInfo h)
        {
            h.Damage = j.Int("damage", h.Damage);
            h.Hitstun = j.Int("hitstun", h.Hitstun);
            h.Blockstun = j.Int("blockstun", h.Blockstun);
            bool pb = j.Has("pushback");
            h.Pushback = j.Int("pushback", h.Pushback);
            h.PushbackBlock = j.Int("pushbackBlock", pb ? h.Pushback : h.PushbackBlock);
            h.Level = j.Int("level", h.Level);
            string g = j.Str("guard");
            if (g != null) h.Guard = (Guard)Enum.Parse(typeof(Guard), g, true);
            var l = j["launch"];
            if (l != null) { h.Launch = l.Type == JsonValue.Kind.Arr; h.LaunchVx = l.At(0); h.LaunchVy = l.At(1); }
            h.Knockdown = j.Bool("knockdown", h.Knockdown);
            h.WallBounce = j.Bool("wallBounce", h.WallBounce);
            h.Nullify = j.Bool("nullify", h.Nullify);
            h.Juggle = j.Int("juggle", h.Juggle);
            h.PullTo = j.Int("pullTo", h.PullTo);
            h.Chip = j.Int("chip", h.Chip);
            return h;
        }
    }
}
