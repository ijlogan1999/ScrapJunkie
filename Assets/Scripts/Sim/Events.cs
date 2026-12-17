namespace ScrapCircuit.Sim
{
    /// <summary>Output-only events for the presentation layer (VFX, SFX, onomatopoeia). Never read by sim logic.</summary>
    public enum EventType
    {
        RoundStart,     // A = round number
        Fight,
        MoveStart,      // Player, A = move index
        Swing,          // Player, A = level (first active frame of a strike or throw)
        Hit,            // Player = victim, X/Y = contact point, A = level, B = damage
        Block,          // Player = defender, A = level, B = chip damage
        ArmorHit,       // Player = armored fighter, A = level, B = damage
        Parry,          // Player = parrying fighter
        Counter,        // Player = fighter whose counter stance triggered
        Grab,           // Player = thrower
        ThrowHit,       // Player = victim, B = damage
        Tech,           // throw tech
        Jump, Land, Dash, BackDash, AirDash,   // Player
        Knockdown,      // Player
        Teleport,       // Player, X/Y = origin, A = destination x
        WallSplat,      // Player = victim
        ComboEnd,       // Player = victim, A = hits, B = damage
        MeterFull,      // Player
        SuperFlash,     // Player, A = move index
        Spawn,          // Player = owner, A = actor def index, B = actor id
        ActorHit,       // Player = victim, A = actor def index, B = actor id
        ActorGone,      // A = actor def index, B = actor id, Player = 1 if destroyed/exploded, 0 if expired
        ActorBounce,    // A = actor def index, B = actor id
        Clash,          // two projectiles cancelled each other
        Fizzle,         // Player; an action had no effect (e.g. projectile limit, drone rebuilding)
        DroneCmd,       // Player, A = DroneCmd
        Custom,         // Player, A = index into GameData.EventNames (move "event" effects)
        KO,             // Player = loser (2 = double KO)
        TimeUp,
        RoundEnd,       // Player = winner (2 = draw)
        CardOffer,      // Player = picker
        CardMove,       // Player = picker, A = cursor
        CardPicked,     // Player = picker, A = card id (0..14 upgrade, 100 + n = unlock special n), B = 1 if timed out
        MatchEnd        // Player = winner
    }

    public struct SimEvent
    {
        public EventType Type;
        public int Player, X, Y, A, B;
    }
}
