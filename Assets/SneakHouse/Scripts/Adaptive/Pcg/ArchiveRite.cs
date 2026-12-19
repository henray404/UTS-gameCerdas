using UnityEngine;

namespace SneakHouse.Pcg
{
    // Both stops sit on the validated stair route, away from furniture and the archive loot socket.
    internal sealed class ArchiveRite
    {
        private enum Rite { Toll, Vigil, Seal }
        private readonly Rite rite;
        private readonly GameSession game;
        private readonly Transform annex;
        private readonly AudioSource voice;
        private readonly LineRenderer mark;
        private bool armed;
        private float vigil;
        internal bool Complete { get; private set; }
        internal string Title => rite == Rite.Toll ? "Death knell" : rite == Rite.Vigil ? "Dark vigil" : "Broken seal";
        internal string Hint => Complete
            ? (game.PracticeRun ? "Rite fulfilled." : "Rite fulfilled. The bonus is paid when you extract.")
            : rite switch
        {
            Rite.Toll => "Ring the upstairs memorial bell. The sound carries.",
            Rite.Vigil when Near => "[T] Light off. Stay in the circle for 3 seconds.",
            Rite.Vigil => "Keep a dark vigil at the upstairs memorial.",
            Rite.Seal when !armed => "Break the ward on the landing above the stairs.",
            _ => "Bind the seal at the memorial beyond the landing."
        };
        internal string Prompt => Complete || !Near ? null : rite switch
        {
            Rite.Toll => "E   Ring the bell",
            Rite.Seal => armed ? "E   Bind the seal" : "E   Break the ward",
            _ => null
        };
        private bool Near => !game.player.IsHidden && (game.player.transform.position - mark.transform.position).sqrMagnitude < 1.12f;
        private static Vector3 Memorial => ModularAnnex.RoomCenter + Vector3.forward * 1.13f;

        internal ArchiveRite(GameSession game, Transform annex, int day)
        {
            this.game = game;
            this.annex = annex;
            rite = (Rite)((day - 2) % 3);
            Vector3 landing = new Vector3(0, ModularAnnex.UpperFloor, (ModularAnnex.StairEnd + ModularAnnex.BalconyEnd) * .5f);
            mark = ModularHouseArt.FloorRing(annex, Title, rite == Rite.Seal ? landing : Memorial, .82f, .053f,
                EstateArt.SignalMaterial, new Color(1f, .65f, .2f));
            if (rite == Rite.Toll)
                EstateArt.AddMemorialBell(annex, new Vector3(.31f, ModularAnnex.UpperFloor + 1.175f, ModularAnnex.RoomEnd - .30f));
            voice = mark.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.clip = Resources.Load<AudioClip>("Horror/Audio/" + (rite == Rite.Toll ? "estate-votive" : "estate-clockwork"));
            voice.pitch = rite == Rite.Toll ? .7f : .86f;
            // 3D at the memorial, on the SFX bus: the chime comes from the rite, not from inside the player's head.
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 1.5f;
            voice.maxDistance = 14f;
            voice.dopplerLevel = 0f;
        }

        private void Chime()
        {
            voice.volume = AudioSettingsStore.Gain(AudioBus.Sfx);
            voice.Play();
        }

        internal void Tick(float seconds, bool lit)
        {
            if (Complete || rite != Rite.Vigil) return;
            vigil = !lit && Near ? vigil + seconds : 0;
            mark.widthMultiplier = .053f + .12f * Mathf.Clamp01(vigil / 3f);
            if (vigil >= 3f) Resolve();
        }

        internal bool Interact()
        {
            if (Prompt == null) return false;
            if (rite == Rite.Seal && !armed)
            {
                armed = true;
                mark.transform.position = annex.TransformPoint(Memorial + Vector3.up * .035f);
                Chime();
                game.Notify(Hint);
                return true;
            }
            // The bell is captioned by the audio cue HorrorScares plays for this noise (memorial-bell, same 24 m).
            if (rite == Rite.Toll) game.EmitNoise(mark.transform.position, 24f, "Memorial bell");
            Resolve();
            return true;
        }

        private void Resolve()
        {
            Complete = true;
            mark.enabled = false;
            Chime();
            game.Notify(game.PracticeRun ? Title + " complete."
                : Title + " complete. +" + ExpeditionLoop.RiteBonus + " marks if you extract.", NoticeLevel.Warning);
            game.Telemetry?.LogEvent("ArchiveRite", mark.transform.position, Title);
        }
    }
}
