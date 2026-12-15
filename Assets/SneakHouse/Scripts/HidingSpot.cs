using UnityEngine;

namespace SneakHouse
{
    public class HidingSpot : MonoBehaviour
    {
        public string displayName="bush";
        public Transform anchor, inspectionPoint;
        [Min(.3f)] public float interactionRadius=1.25f;
        public PlayerHiding Occupant { get; private set; }
        public Vector3 Approach => inspectionPoint!=null?inspectionPoint.position:transform.position;
        private string hiddenText, hidePrompt;
        public string HiddenText => hiddenText ??= displayName=="under desk"?"Hidden under desk":"Hidden in "+displayName;
        public string HidePrompt => hidePrompt ??= "[F] Hide: "+displayName;
        public void Occupy(PlayerHiding player) { Occupant=player; }
        public void Vacate(PlayerHiding player) { if(Occupant==player)Occupant=null; }
        public bool Inspect(GuardBrain guard)
        {
            if(Occupant==null || Vector3.Distance(guard.transform.position,Approach)>1.15f)return false;
            GameSession game = GameSession.Instance;
            if (HunterDecision.Looping || game == null || game.PerformanceTracker == null)
            {
                game?.Catch(guard);
                return true;
            }
            bool died = game.PerformanceTracker.ApplySanityDamage(guard.SanityDamage * 1.25f, out _);
            if (died)
            {
                game.Catch(guard);
                return true;
            }
            PlayerHiding occupant = Occupant;
            occupant.TryExit();
            guard.NotifyHidingHit(Time.time);
            game.Notify("Found in hiding! Sanity " + game.PerformanceTracker.Sanity.ToString("P0"), NoticeLevel.Danger);
            return true;
        }
    }
}
