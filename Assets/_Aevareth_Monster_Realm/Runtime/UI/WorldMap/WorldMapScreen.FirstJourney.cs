using Aevareth.Core;
using Aevareth.Adventure;
using UnityEngine;

namespace Aevareth.UI
{
    public sealed partial class WorldMapScreen
    {
        private FirstJourneyFlow _firstJourney;
        internal Sprite FirstJourneyHero => CharacterSprite();
        internal Sprite FirstJourneyStarter =>
            System.Array.Find(_monsterCatalog, monster => monster != null && monster.Id == AppRoot.Instance?.SavedProfile.StarterId)
                ?.GetFrontForStage(1);
        public JourneyIntroductionView MusicIntroduction => _firstJourney != null ? _firstJourney.Introduction : null;
        public bool MusicTutorialVisible => _firstJourney != null && _firstJourney.IsTutorialVisible;
        public WorldSession MusicSession => _session;
        private bool IsFirstJourneyBlocking=>(_firstJourney!=null&&_firstJourney.IsBlocking)||_realmCinematic!=null||
            (_session!=null&&AppRoot.Instance!=null&&AppRoot.Instance.SavedProfile.OnboardingStage>=JourneyOnboardingStage.Introduction&&AppRoot.Instance.SavedProfile.OnboardingStage<JourneyOnboardingStage.Complete);
        internal void PrepareFirstJourneyPresentation()
        {ClosePlatformerCourse();_worldSelection?.Close();}
        internal bool TryInitializeFirstJourneyWorld()
        {
            if(_session==null||AppRoot.Instance==null)return false;
            var profile = AppRoot.Instance.SavedProfile;
            var starter = profile.StarterId;
            bool startingJourney = profile.OnboardingStage < JourneyOnboardingStage.Complete;
            _realmCatalog=RealmAdventureCatalog.Load();
            if(!_session.TryInitializeAdventure(_realmCatalog,CommerceCatalog.Load(),starter,_monsterCatalog,_maps))return false;
            if(!_session.TryUpdateRecovery(starter,_monsterCatalog)||!_session.EnsureStarterLevel(starter,_monsterCatalog,startingJourney)||
                !_session.InitializeCompanionSkills(starter,_monsterCatalog))return false;
            if(!_session.EnsurePlayableWorld(_maps))return false;
            return true;
        }
        internal bool TryOpenFirstJourneyField()
        {
            if(_session==null||_maps==null||_maps.Length==0||_verdantCourse==null)return false;
            if(string.IsNullOrEmpty(_session.Progress.CurrentMapId))
            { _mapIndex=0;_currentMap=_maps[0]; }
            for(int i=0;i<_maps.Length;i++)if(_maps[i]!=null&&_maps[i].Id==_session.Progress.CurrentMapId){_mapIndex=i;_currentMap=_maps[i];break;}
            if(_currentMap==null)return false;RefreshPresentation();OpenExploration();return IsPlatformerOpen;
        }
        internal void FinishFirstJourneyPresentation()
        {
            SetTravelControls(true);
            if (IsPlatformerOpen) TryPlayRealmArrival();
            if (!IsModalOpen) _platformerView?.RestoreFocus();
        }

        internal WorldSession GetVerdantTutorialSession()
        {
            var profile = AppRoot.Instance?.SavedProfile;
            return _currentMap?.Id == "verdant-reach" && _session != null && !_session.IsWorldCompleted(_currentMap) &&
                profile != null && (profile.HomeTutorial != HomeTutorialStatus.NotOffered ||
                profile.BattleTutorial != HomeTutorialStatus.NotOffered) ? _session : null;
        }
    }
}
