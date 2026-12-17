using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using ScrapCircuit.Sim;
using SimEventType = ScrapCircuit.Sim.EventType;

namespace ScrapCircuit.Game
{
    /// <summary>
    /// Sound effects: pooled one-shot sources, UI sounds, a looping ambience source and an (empty) music source.
    /// Routes through Resources/Audio/MainMixer (groups SFX, UI, Ambience, Music) when it exists; otherwise the
    /// same volume settings are applied directly to the sources.
    /// </summary>
    public sealed class AudioSystem : MonoBehaviour
    {
        public enum Bus { Sfx, Ui, Ambience, Music }

        const int PoolSize = 20;
        readonly List<AudioSource> pool = new List<AudioSource>();
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, int> lastVariation = new Dictionary<string, int>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        readonly AudioMixerGroup[] groups = new AudioMixerGroup[4];
        readonly float[] busVolume = { 1f, 1f, 1f, 1f };       // used only when the mixer cannot take the value
        AudioMixer mixer;
        AudioSource uiSource, ambSource;
        GameSettings settings;
        int next;
        float ambTarget;
        string ambName;

        /// <summary>Silent, clip-less source routed to the Music mixer group. Assign a clip and Play() to add music later.</summary>
        public AudioSource MusicSource { get; private set; }

        public void Init(GameSettings s)
        {
            settings = s;
            mixer = Resources.Load<AudioMixer>("Audio/MainMixer");
            string[] names = { "SFX", "UI", "Ambience", "Music" };
            if (mixer != null)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    AudioMixerGroup[] found = mixer.FindMatchingGroups(names[i]);
                    if (found != null && found.Length > 0) groups[i] = found[0];
                }
            }
            for (int i = 0; i < PoolSize; i++) pool.Add(NewSource("Sfx" + i, Bus.Sfx));
            uiSource = NewSource("Ui", Bus.Ui);
            ambSource = NewSource("Ambience", Bus.Ambience);
            ambSource.loop = true;
            MusicSource = NewSource("Music", Bus.Music);
            MusicSource.loop = true;
            ApplyVolumes();
        }

        AudioSource NewSource(string name, Bus bus)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.outputAudioMixerGroup = groups[(int)bus];
            return src;
        }

        static float ToDb(float linear) { return linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f; }

        /// <summary>Pushes the settings' volumes to the mixer, or to the fallback multipliers.</summary>
        public void ApplyVolumes()
        {
            if (settings == null) return;
            float[] vols = { settings.SfxVolume, settings.UiVolume, settings.AmbienceVolume, settings.MusicVolume };
            string[] exposed = { "SfxVol", "UiVol", "AmbVol", "MusicVol" };
            bool masterOk = mixer != null && mixer.SetFloat("MasterVol", ToDb(settings.MasterVolume));
            for (int i = 0; i < vols.Length; i++)
            {
                bool ok = mixer != null && groups[i] != null && mixer.SetFloat(exposed[i], ToDb(vols[i]));
                busVolume[i] = (ok ? 1f : vols[i]) * (masterOk ? 1f : settings.MasterVolume);
            }
            if (ambSource != null) ambSource.volume = ambTarget * busVolume[(int)Bus.Ambience];
            if (MusicSource != null) MusicSource.volume = busVolume[(int)Bus.Music];
        }

        AudioClip Clip(string name)
        {
            AudioClip c;
            if (clips.TryGetValue(name, out c)) return c;
            c = Resources.Load<AudioClip>("SFX/" + name);
            clips[name] = c;      // cache misses too
            return c;
        }

        /// <summary>Plays a one-shot gameplay sound. pitchVar is the +/- random pitch range.</summary>
        public void Play(string name, float volume = 1f, float pitchVar = 0.04f, float pitch = 1f)
        {
            AudioClip c = Clip(name);
            if (c == null) return;
            float now = Time.unscaledTime, last;
            if (lastPlayed.TryGetValue(name, out last) && now - last < 0.03f) return;   // avoid same-frame stacking
            lastPlayed[name] = now;
            AudioSource src = pool[next];
            next = (next + 1) % pool.Count;
            src.Stop();
            src.clip = c;
            src.pitch = pitch + Random.Range(-pitchVar, pitchVar);
            src.volume = volume * busVolume[(int)Bus.Sfx];
            src.Play();
        }

        /// <summary>Plays one of name_1..name_3 at random without repeating the previous choice.</summary>
        public void PlayVar(string name, float volume = 1f)
        {
            int last;
            lastVariation.TryGetValue(name, out last);
            int pick = Random.Range(1, 4);
            if (pick == last) pick = pick % 3 + 1;
            lastVariation[name] = pick;
            if (Clip(name + "_" + pick) != null) Play(name + "_" + pick, volume);
            else Play(name + "_1", volume);
        }

        public void PlayUi(string name, float volume = 1f)
        {
            AudioClip c = Clip(name);
            if (c == null || uiSource == null) return;
            uiSource.pitch = 1f;
            uiSource.PlayOneShot(c, volume * busVolume[(int)Bus.Ui]);
        }

        /// <summary>Starts a looping ambience clip (null stops it).</summary>
        public void SetAmbience(string name)
        {
            if (ambSource == null || name == ambName) return;
            ambName = name;
            AudioClip c = name != null ? Clip(name) : null;
            ambSource.Stop();
            ambSource.clip = c;
            ambTarget = c != null ? 1f : 0f;
            ambSource.volume = ambTarget * busVolume[(int)Bus.Ambience];
            if (c != null) ambSource.Play();
        }

        // ------------------------------------------------------------ sim events

        public void HandleEvent(GameSim sim, SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.RoundStart: Play("round_start", 1f, 0f); break;
                case SimEventType.Fight: Play("fight", 1f, 0f); break;
                case SimEventType.MoveStart:
                {
                    MoveDef mv = e.A >= 0 && e.A < sim.Data.Moves.Count ? sim.Data.Moves[e.A] : null;
                    if (mv == null) break;
                    if (mv.Anim == "parry") Play("parry_whiff", 0.5f);
                    else if (mv.Anim == "emp") Play("emp_burst", 0.85f);
                    else if (mv.Anim == "stomp") Play("whiff_heavy", 0.5f);
                    break;
                }
                case SimEventType.Swing:
                    Play(e.A <= 0 ? "whiff_light" : e.A == 1 ? "whiff_medium" : "whiff_heavy", 0.5f, 0.08f);
                    break;
                case SimEventType.Hit:
                    if (e.A <= 0) PlayVar("hit_light", 0.7f);
                    else if (e.A == 1) PlayVar("hit_medium", 0.85f);
                    else if (e.A == 2) PlayVar("hit_heavy", 1f);
                    else if (e.A == 3) Play("hit_special", 1f);
                    else Play("hit_super", 1f);
                    break;
                case SimEventType.Block: Play(e.A < 2 ? "block_light" : "block_heavy", e.A < 2 ? 0.7f : 0.85f); break;
                case SimEventType.ArmorHit: Play("armor_absorb", 0.7f); break;
                case SimEventType.Parry: Play("parry", 0.85f, 0f); break;
                case SimEventType.Counter: Play("parry", 0.85f, 0f, 0.85f); break;
                case SimEventType.Grab: Play("grab", 0.7f); break;
                case SimEventType.ThrowHit: Play("throw_slam", 1f); break;
                case SimEventType.Tech: Play("throw_tech", 0.7f); break;
                case SimEventType.Jump: Play("jump", 0.5f); break;
                case SimEventType.Land: Play("land", 0.5f); break;
                case SimEventType.Dash:
                case SimEventType.BackDash: Play("dash", 0.5f); break;
                case SimEventType.AirDash: Play("airdash", 0.5f); break;
                case SimEventType.Knockdown: Play("knockdown", 0.85f); break;
                case SimEventType.Teleport: Play("teleport", 0.5f); break;
                case SimEventType.WallSplat: Play("wall_splat", 1f); break;
                case SimEventType.MeterFull: Play("meter_full", 0.7f, 0f); break;
                case SimEventType.SuperFlash: Play("super_flash", 0.85f, 0f); break;
                case SimEventType.Spawn: PlaySpawn(sim.Data.Actors[e.A]); break;
                case SimEventType.ActorHit:
                    Play(sim.Data.Actors[e.A].Kind == ActorKind.Echo ? "echo_hit" : "projectile_hit", 0.7f);
                    break;
                case SimEventType.ActorGone:
                    if (e.Player == 1)
                    {
                        ActorKind k = sim.Data.Actors[e.A].Kind;
                        if (k == ActorKind.Drone || k == ActorKind.Turret) Play("drone_destroy", 0.5f);
                        else if (k == ActorKind.Projectile || k == ActorKind.Arc) Play("projectile_hit", 0.4f);
                    }
                    break;
                case SimEventType.ActorBounce: Play("block_light", 0.5f, 0.1f, 1.3f); break;
                case SimEventType.Clash: Play("projectile_hit", 0.7f); break;
                case SimEventType.Fizzle: Play("ui_error", 0.4f); break;
                case SimEventType.DroneCmd: Play("drone_shot", 0.5f); break;
                case SimEventType.Custom:
                {
                    string name = e.A >= 0 && e.A < sim.Data.EventNames.Count ? sim.Data.EventNames[e.A] : "";
                    if (Clip(name) != null) Play(name, 0.6f);
                    else if (name.Contains("steam") || name.Contains("vent")) Play("steam_vent", 0.5f);
                    else if (name.Contains("grapple")) Play("grapple_fire", 0.5f);
                    else if (name.Contains("emp")) Play("emp_burst", 0.85f);
                    else if (name.Contains("slam") || name.Contains("quake")) Play("shockwave", 0.85f);
                    else if (name.Contains("laser")) Play("laser_fire", 0.7f);
                    break;
                }
                case SimEventType.KO: Play("ko", 1f, 0f); break;
                case SimEventType.TimeUp: Play("round_win", 0.8f, 0f, 0.8f); break;
                case SimEventType.RoundEnd: Play("round_win", 1f, 0f); break;
                case SimEventType.MatchEnd: Play("match_win", 1f, 0f); break;
                case SimEventType.CardOffer: PlayUi("card_reveal"); break;
                case SimEventType.CardMove: PlayUi("card_hover"); break;
                case SimEventType.CardPicked: PlayUi("upgrade_pick"); break;
            }
        }

        void PlaySpawn(ActorDef d)
        {
            string vis = ((d.Visual ?? "") + " " + (d.Id ?? "")).ToLowerInvariant();
            switch (d.Kind)
            {
                case ActorKind.Projectile:
                    if (vis.Contains("turret")) Play("turret_fire", 0.7f);
                    else if (vis.Contains("drone")) Play("drone_shot", 0.5f);
                    else if (vis.Contains("laser")) Play("laser_fire", 0.7f);
                    else Play("projectile_fire", 0.5f);
                    break;
                case ActorKind.Beam: Play("laser_fire", 0.8f); break;
                case ActorKind.Arc: Play("arc_fire", 0.7f); break;
                case ActorKind.Mine: Play("mine_arm", 0.5f); break;
                case ActorKind.Drone: Play("drone_deploy", 0.5f); break;
                case ActorKind.Turret: Play("turret_place", 0.5f); break;
                case ActorKind.Wave: Play("shockwave", 0.85f); break;
                case ActorKind.Explosion: Play(vis.Contains("mine") ? "mine_explode" : "explosion", 1f); break;
            }
        }
    }
}
