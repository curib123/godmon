using System;
using System.Collections.Generic;
using Aevareth.Adventure;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
namespace Aevareth.UI
{
    /// <summary>Read-only authored quest progress with explicit earned postgame commands.</summary>
    public sealed class AdventureJournalView:MonoBehaviour
    {
        [SerializeField] private RealmPanel _panel;
        [SerializeField] private Image _rowTemplate;
        [SerializeField] private Text _textTemplate,_headingTemplate;
        [SerializeField] private Button _buttonTemplate,_primaryButtonTemplate;
        private WorldSession _session;
        private RealmAdventureCatalog _catalog;
        private CommerceCatalog _commerce;
        private MonsterDefinition[] _monsters;
        private string _starter;
        private Action<RealmChallenge> _launch;
        private Action _changed;
        [SerializeField] private RectTransform _list;
        [SerializeField] private ScrollRect _entries;
        private string _evidenceQuestId;
        private float _questScrollPosition=1f;
        private readonly float[] _tabScroll={1f,1f,1f};
        [SerializeField] private Button[] _tabs;
        private string _resumeFocusName,_resumeEvidence,_worldId;
        private float _evidenceScroll=1f,_rowTop;
        private int TabIndex=>_challenges?2:_sideQuests?1:0;
        private CommerceUiTheme _theme;
        private bool _challenges;
        private bool _sideQuests;
        private bool _atHome;
        private Action _goHome,_epilogue,_worlds;
        private MapDefinition _map;
        private Action<string> _guide;
        [SerializeField] private Text _status;
        private int _lastCommandFrame=-1;
        private bool _building,_measuring,_fontMetricsDirty;
        private Vector2 _measuredViewport;
        private float _measuredWidth;
        private int _settlePasses;
        private void OnEnable(){Canvas.willRenderCanvases+=CheckLayout;Font.textureRebuilt+=FontRebuilt;}
        private void OnDisable(){Canvas.willRenderCanvases-=CheckLayout;Font.textureRebuilt-=FontRebuilt;}
        private void FontRebuilt(Font font){if(IsOpen&&!_measuring)_fontMetricsDirty=true;}
        public void ApplyLayout(){_panel?.ApplyLayout();ReflowRows(true);}
        private void CheckLayout()=>ReflowRows(false);
        public bool IsOpen=>_panel!=null&&_panel.IsOpen;
        public void Open(WorldSession session,RealmAdventureCatalog catalog,CommerceCatalog commerce,string starter,MonsterDefinition[] monsters,Action<RealmChallenge> launch,Action changed,Action closed,bool atHome,Action goHome,Action epilogue,MapDefinition map=null,Action<string> guide=null,Action worlds=null)
        {
            _map=map;_guide=guide;_worlds=worlds;
            _session=session;_catalog=catalog;_commerce=commerce;_starter=starter;_monsters=monsters;_launch=launch;_changed=changed;_theme=CommerceUiTheme.Load();_atHome=atHome;_goHome=goHome;_epilogue=epilogue;
            if(_worldId!=session.Progress.CurrentMapId){_challenges=false;_sideQuests=false;_resumeEvidence=null;_resumeFocusName=null;_worldId=session.Progress.CurrentMapId;for(int i=0;i<3;i++)_tabScroll[i]=1f;}
#if UNITY_EDITOR
            if(_panel==null&&!Application.isPlaying)Author(_theme);
#endif
            if(_panel==null)throw new InvalidOperationException("Journal requires its editor-authored hierarchy.");
            _panel.Open("Journey Journal",_theme,()=>{RememberNavigation();closed?.Invoke();});
            _tabs[2].GetComponentInChildren<Text>().text=_session.ScenariosEnabled?"Milestones":"Postgame";
            if(_session.ScenariosEnabled)_resumeEvidence=null;
            _tabs[0].onClick.RemoveAllListeners();_tabs[0].onClick.AddListener(ShowStory);
            _tabs[1].onClick.RemoveAllListeners();_tabs[1].onClick.AddListener(ShowSideQuests);
            _tabs[2].onClick.RemoveAllListeners();_tabs[2].onClick.AddListener(()=>SwitchTab(2));
            _panel.SetBackHandler(BackFromEvidence);
            string evidence=_resumeEvidence;Show(_challenges);
            if(!string.IsNullOrEmpty(evidence)){ShowEvidence(evidence);_entries.verticalNormalizedPosition=_evidenceScroll;}
            RestoreFocus(_resumeFocusName);_panel.PreserveRestoredScroll();
        }
#if UNITY_EDITOR
        public void Author(CommerceUiTheme theme)
        {
            if(_panel!=null)return;
            _theme=theme;_panel=GetComponent<RealmPanel>()??gameObject.AddComponent<RealmPanel>();_panel.Author(theme);
            var body=_panel.Body;
            _tabs=new[]{
                CommerceUi.Button("Journal Quest Tab",body,"Story",_theme,.015f,.825f,.315f,.89f,null,false,38),
                CommerceUi.Button("Journal Side Quest Tab",body,"Side quests",_theme,.34f,.825f,.66f,.89f,null,false,38),
                CommerceUi.Button("Journal Challenge Tab",body,"Postgame",_theme,.685f,.825f,.985f,.89f,null,false,38)};
            foreach(var tab in _tabs)
            {
                var rect=(RectTransform)tab.transform;rect.anchorMin=new Vector2(rect.anchorMin.x,1);rect.anchorMax=new Vector2(rect.anchorMax.x,1);
                rect.pivot=new Vector2(.5f,1);rect.anchoredPosition=Vector2.zero;rect.sizeDelta=new Vector2(0,124);
            }
            _entries=CommerceUi.Scroll("Journal Entries",body,.015f,.015f,.985f,.81f,out _list);
            var entriesRect=(RectTransform)_entries.transform;entriesRect.anchorMax=new Vector2(.985f,1);entriesRect.offsetMax=new Vector2(0,-140);
            _status=CommerceUi.Text("Journal Status",body,"",theme,.015f,0,.985f,.06f,36);
            var templates=CommerceUi.Rect("Journal Authored Templates",transform);
            _rowTemplate=CommerceUi.Surface("Journal Row Template",templates,theme);
            _textTemplate=CommerceUi.Text("Journal Text Template",templates,"",theme,0,0,1,1,38);
            _headingTemplate=CommerceUi.Text("Journal Heading Template",templates,"",theme,0,0,1,1,42,true);
            _buttonTemplate=CommerceUi.Button("Journal Action Template",templates,"",theme,0,0,1,1,null,false,42);
            _primaryButtonTemplate=CommerceUi.Button("Journal Primary Action Template",templates,"",theme,0,0,1,1,null,true,42);
            templates.gameObject.SetActive(false);
        }
#endif
        private Image CloneSurface(string name,Transform parent,CommerceUiTheme theme)
        {
            var row=Instantiate(_rowTemplate,parent,false);row.name=name;row.gameObject.SetActive(true);return row;
        }
        private Text CloneText(string name,Transform parent,string value,CommerceUiTheme theme,float left,float bottom,float right,float top,int size=32,bool heading=false)
        {
            var text=Instantiate(heading?_headingTemplate:_textTemplate,parent,false);text.name=name;text.text=value;
            text.fontSize=size;text.resizeTextMaxSize=size;text.resizeTextMinSize=Mathf.Min(22,size);
            CommerceUi.Region(text.rectTransform,left,bottom,right,top);text.gameObject.SetActive(true);return text;
        }
        private Button CloneButton(string name,Transform parent,string caption,CommerceUiTheme theme,float left,float bottom,float right,float top,Action action,bool primary=true,int size=32)
        {
            var button=Instantiate(primary?_primaryButtonTemplate:_buttonTemplate,parent,false);button.name=name;
            var label=button.GetComponentInChildren<Text>(true);label.text=caption;label.fontSize=size;label.resizeTextMaxSize=size;label.resizeTextMinSize=Mathf.Min(22,size);
            button.onClick.RemoveAllListeners();if(action!=null)button.onClick.AddListener(()=>action());
            CommerceUi.Region((RectTransform)button.transform,left,bottom,right,top);button.gameObject.SetActive(true);return button;
        }
        private void ShowStory()=>SwitchTab(0);
        private void ShowSideQuests()=>SwitchTab(1);
        private void RememberNavigation()
        {
            if(_entries==null)return;
            if(_evidenceQuestId!=null){_resumeEvidence=_evidenceQuestId;_evidenceScroll=_entries.verticalNormalizedPosition;}
            else{_resumeEvidence=null;_tabScroll[TabIndex]=_entries.verticalNormalizedPosition;}
            var selected=EventSystem.current!=null?EventSystem.current.currentSelectedGameObject:null;
            if(selected!=null&&selected.transform.IsChildOf(_panel.Body))_resumeFocusName=selected.name;
        }
        private void SwitchTab(int tab)
        {
            RememberNavigation();_challenges=tab==2;_sideQuests=tab==1;_resumeEvidence=null;
            Show(_challenges);CommerceUi.Focus(_tabs[TabIndex]);
        }
        private void RestoreFocus(string name)
        {
            if(string.IsNullOrEmpty(name))return;
            foreach(var button in _panel.Body.GetComponentsInChildren<Button>())if(button.name==name){CommerceUi.Focus(button);break;}
        }
        public void Show(bool challenges)
        {
            _building=true;_challenges=challenges;_evidenceQuestId=null;SetStatus(string.Empty);
            CommerceUi.Clear(_list);Canvas.ForceUpdateCanvases();int index=0;_rowTop=0;
            for(int i=0;i<_tabs.Length;i++)
            {
                bool selected=i==TabIndex;var face=_tabs[i].GetComponent<Image>();
                face.color=selected?CommerceUi.Ink:CommerceUi.Paper;
                _tabs[i].GetComponentInChildren<Text>().color=selected?CommerceUi.Paper:CommerceUi.Ink;
            }
            if(!_atHome&&_map!=null)
            {
                if (!_sideQuests && !_challenges) BuildCampaignRouteChoice(ref index);
                var navigation=Row("Journal Travel",index++,1);float top=18;
                var home=CloneButton("Journal Return Home",navigation,"Return Home",_theme,0,0,1,1,()=>{Close();_goHome?.Invoke();},false,38);
                PlaceRow((RectTransform)home.transform,top,144);top+=162;
                var worlds=CloneButton("Journal World Map",navigation,"World Map",_theme,0,0,1,1,()=>{Close();_worlds?.Invoke();},false,38);
                PlaceRow((RectTransform)worlds.transform,top,144);FinishRow(navigation,top+162);
            }
            if(_session.ScenariosEnabled)BuildScenarios(ref index);
            else if(_challenges)BuildChallenges(ref index);else
            {
                string worldId = _session.Progress.CurrentMapId;
                if(!_sideQuests)
                {
                    var pages=StoryChronicle.Entries(_session.Progress);
                    var heading=Row("Journal Story Heading",index++,1);float headingTop=18;
                    RowText("Story Heading Text",heading,StoryChronicle.Heading,ref headingTop,46,true);
                    if(pages.Count==0)RowText("Story Empty Text",heading,StoryChronicle.EmptyText,ref headingTop,38);
                    FinishRow(heading,headingTop+10);
                    for(int page=0;page<pages.Count;page++)
                    {
                        var entry=Row("JournalStory_"+page,index++,1);float entryTop=18;
                        RowText("Story Page Title",entry,pages[page].Title,ref entryTop,42,true);
                        RowText("Story Page Text",entry,pages[page].Text,ref entryTop,38);
                        FinishRow(entry,entryTop+10);
                    }
                }
                if (_sideQuests) BuildCampaignMilestones(ref index);
                bool tales=false;
                foreach(var quest in _catalog.Quests)
                {
                    if(quest==null||quest.Retired||!string.IsNullOrEmpty(quest.MapId)&&quest.MapId!=worldId||quest.Optional!=_sideQuests)continue;
                    int completed=0;
                    foreach(var id in quest.ActivityIds)if(_session.IsAdventureComplete(id))completed++;
                    if (quest.IsLocalJob && !_atHome && _map != null && completed == 0 &&
                        (_session.CanOfferLocalJob(quest) || _session.IsLocalJobActive(quest)))
                    {
                        BuildJob(quest, ref index);
                        continue;
                    }
                    if(completed==0)continue;   // nothing done yet, nothing to tell
                    if(!tales&&!_sideQuests)
                    {
                        tales=true;var tellings=Row("Journal Tales Heading",index++,1);float tellingsTop=18;
                        RowText("Tales Heading Text",tellings,"Tales you have followed",ref tellingsTop,40,true);FinishRow(tellings,tellingsTop+10);
                    }
                    var face=Row("JournalQuest_"+quest.Id,index++,1);float top=18;
                    RowText("Quest Title",face,quest.Title,ref top,42,true);
                    RowText("Quest Saved Progress",face,completed>=quest.ActivityIds.Length?"A finished tale":"A tale in progress \u00b7 "+completed+(completed==1?" step":" steps")+" done",ref top,34);
                    string questId=quest.Id;
                    var action=CloneButton("JournalEvidence_"+quest.Id,face,"Read this tale",_theme,0,0,1,1,()=>ShowEvidence(questId),false,42);
                    PlaceRow((RectTransform)action.transform,top,144);top+=162;FinishRow(face,top);
                }
                if(_sideQuests&&_map!=null&&_guide!=null)
                    foreach(var node in _map.Nodes)
                    {
                        if(node==null)continue;
                        bool habitat=node.Trigger==NodeTrigger.Wild&&node.AllowReplay;
                        if(node.IsStory&&!habitat||!_session.IsNodeVisible(_map,node)||!_session.IsUnlocked(_map,node)||!habitat&&!_session.HasNodeEvent(_map,node))continue;
                        var activity=_session.GetAdventureActivity(_map,node);
                        if (_catalog.FindQuest(activity?.QuestId)?.IsLocalJob == true) continue;
                        if(node.Trigger==NodeTrigger.None&&activity==null||node.Trigger==NodeTrigger.Portal)continue;
                        bool canon=false;foreach(var chapter in _catalog.Chapters)if(chapter!=null&&chapter.MapId==_map.Id&&chapter.MainActivityIds!=null&&Array.IndexOf(chapter.MainActivityIds,activity?.Id)>=0){canon=true;break;}
                        if(canon)continue;
                        var face=Row("JournalVisit_"+node.Id,index++,1);float top=18;
                        RowText("Place Title",face,node.Title,ref top,40,true);
                        string id=node.Id;var visit=CloneButton("Visit_"+id,face,"Visit",_theme,0,0,1,1,()=>{Close();_guide(id);},false,38);
                        PlaceRow((RectTransform)visit.transform,top,144);FinishRow(face,top+162);
                    }
            }
            if(index==0)
            {
                var empty=Row("Journal Empty",0,1);float top=18;
                RowText("No Current Quests",empty,_sideQuests?"Nothing here yet. Wild habitats and hidden guardians will appear here as you find them.":"No tales have been told in this realm yet.",ref top,38);FinishRow(empty,top+18);
            }
            _list.sizeDelta=new Vector2(0,Mathf.Max(1,_rowTop));_panel.Ready();
            Canvas.ForceUpdateCanvases();_entries.StopMovement();_entries.verticalNormalizedPosition=_tabScroll[TabIndex];
            _building=false;_settlePasses=2;ReflowRows(true);
        }

        private void BuildCampaignRouteChoice(ref int index)
        {
            if (_guide == null || !_session.TryGetCampaignRouteChoice(_map, out _, out string hunt, out string cache)) return;
            var row = Row("Journal Route Choice", index++, 1);
            float top = 18;
            RowText("Route Choice Title", row, "Hunt or find supplies", ref top, 42, true);
            RowText("Route Choice Hint", row, "Either advances the story.", ref top, 38);
            var huntButton = CloneButton("Journal Track Hunt", row, "Track hunt", _theme, 0, 0, 1, 1,
                () => { Close(); _guide(hunt); }, false, 38);
            PlaceRow((RectTransform)huntButton.transform, top, 144);
            top += 162;
            var cacheButton = CloneButton("Journal Track Cache", row, "Track cache", _theme, 0, 0, 1, 1,
                () => { Close(); _guide(cache); }, false, 38);
            PlaceRow((RectTransform)cacheButton.transform, top, 144);
            FinishRow(row, top + 162);
        }

        private void BuildCampaignMilestones(ref int index)
        {
            var map = _map ?? Array.Find(_catalog.Worlds, world => world != null && world.Id == _session.Progress.CurrentMapId);
            foreach (var objective in _session.GetGameplayObjectives(map))
            {
                if (!objective.Optional || !objective.Available || string.IsNullOrEmpty(objective.RewardId)) continue;
                var reward = _catalog.FindScenarioReward(objective.RewardId);
                if (reward == null) continue;
                var row = Row("CampaignObjective_" + objective.Id, index++, 1);
                float top = 18;
                RowText("Side Objective", row, objective.Title, ref top, 42, true);
                foreach (var grant in reward.Items ?? Array.Empty<ItemGrant>())
                {
                    var item = _commerce?.FindItem(grant.ItemId);
                    if (item != null)
                    {
                        string label = item.DisplayName + (grant.Count == 1 ? string.Empty : " ×" + grant.Count);
                        RowText("Side Objective Reward", row, objective.Completed ? label + " earned" : "Earn " + label, ref top, 38);
                    }
                }
                FinishRow(row, top + 18);
            }
        }

        private void BuildScenarios(ref int index)
        {
            if(_challenges){BuildScenarioMilestones(ref index);BuildCodexRewards(ref index);return;}
            int initial=index;
            foreach(var quest in _session.ScenarioCatalog.Scenarios)
            {
                if(quest==null||!quest.Enabled||(quest.Kind!=ScenarioQuestKind.Main)!=_sideQuests)continue;
                var status=_session.Progress.GetScenarioStatus(quest.Id);
                bool available=_sideQuests&&status==ScenarioQuestStatus.Inactive&&_session.CanStartScenario(quest.Id);
                if(_sideQuests)
                {
                    if(status==ScenarioQuestStatus.Inactive&&!available)continue;
                    if(status!=ScenarioQuestStatus.Active&&!available&&quest.WorldId!=_session.Progress.CurrentMapId)continue;
                }
                else if(quest.Id!=_session.Progress.MainScenarioId||status!=ScenarioQuestStatus.Active)continue;
                BuildScenarioQuest(quest,status,available,ref index);
            }
            if(index==initial)
            {
                var empty=Row("Scenario Journal Empty",index++,1);float top=18;
                RowText("Scenario Empty Text",empty,_sideQuests?"No optional quests are available here yet.":"No main quest is active.",ref top,38);
                FinishRow(empty,top+18);
            }
            if(_sideQuests)return;
            var pages=StoryChronicle.EntriesFor(_session);
            var heading=Row("Journal Story Heading",index++,1);float headingTop=18;
            RowText("Story Heading Text",heading,StoryChronicle.Heading,ref headingTop,46,true);
            if(pages.Count==0)RowText("Story Empty Text",heading,StoryChronicle.EmptyTextFor(_session),ref headingTop,38);
            FinishRow(heading,headingTop+10);
            for(int page=0;page<pages.Count;page++)
            {
                var row=Row("JournalStory_"+page,index++,1);float top=18;
                RowText("Story Page Title",row,pages[page].Title,ref top,42,true);
                RowText("Story Page Text",row,pages[page].Text,ref top,38);
                FinishRow(row,top+10);
            }
        }

        private void BuildScenarioQuest(ScenarioQuestDefinition quest,ScenarioQuestStatus status,bool available,ref int index)
        {
            var row=Row("ScenarioQuest_"+quest.Id,index++,1);float top=18;
            RowText("Quest Title",row,quest.Title,ref top,42,true);
            if(!string.IsNullOrWhiteSpace(quest.Summary))RowText("Quest Summary",row,quest.Summary,ref top,38);
            var node=status==ScenarioQuestStatus.Active?_session.GetActiveScenarioNode(quest.Id):null;
            RowText("Quest Progress",row,available?"Available":status==ScenarioQuestStatus.Completed?"Completed":
                status==ScenarioQuestStatus.Failed?"Failed":node?.Objective??"In progress",ref top,38);
            if(available)
            {
                var accept=CloneButton("AcceptScenario_"+quest.Id,row,"Accept quest",_theme,0,0,1,1,
                    ()=>RunScenarioCommand(transaction=>_session.TryStartScenario(quest.Id,transaction),"Quest accepted."),true,38);
                PlaceRow((RectTransform)accept.transform,top,144);top+=162;
            }
            else if(node!=null&&_map!=null&&quest.WorldId==_map.Id&&_guide!=null&&!string.IsNullOrWhiteSpace(node.LocationId))
            {
                string location=node.LocationId;
                var guide=CloneButton("VisitScenario_"+quest.Id,row,"Go to objective",_theme,0,0,1,1,()=>{Close();_guide(location);},false,38);
                PlaceRow((RectTransform)guide.transform,top,144);top+=162;
            }
            FinishRow(row,top+18);
        }

        private void BuildScenarioMilestones(ref int index)
        {
            int initial=index;
            var groups=new HashSet<string>(StringComparer.Ordinal);
            foreach(var definition in _session.ScenarioCatalog.ScenarioEndings)
            {
                if(definition==null||!groups.Add(definition.GroupId))continue;
                string saved=_session.Progress.GetScenarioEnding(definition.GroupId);
                var ending=!string.IsNullOrEmpty(saved)?_session.ScenarioCatalog.FindScenarioEnding(saved):
                    ScenarioEndings.Select(_session.ScenarioCatalog,_session.Progress,definition.GroupId,out _,_starter);
                if(ending==null)continue;
                var row=Row("ScenarioEnding_"+definition.GroupId,index++,1);float top=18;
                RowText("Ending Title",row,string.IsNullOrEmpty(saved)?"An ending is ready":ending.Title,ref top,42,true);
                if(string.IsNullOrEmpty(saved))
                {
                    string group=definition.GroupId;
                    var finish=CloneButton("FinishScenario_"+group,row,"Complete this journey",_theme,0,0,1,1,
                        ()=>RunScenarioCommand(transaction=>_session.TrySelectScenarioEnding(group,transaction),"Ending recorded."),true,38);
                    PlaceRow((RectTransform)finish.transform,top,144);top+=162;
                }
                else RowText("Ending Status",row,"Recorded in your story.",ref top,38);
                FinishRow(row,top+18);
            }
            if(index==initial)
            {
                var empty=Row("Scenario Milestones Empty",index++,1);float top=18;
                RowText("Milestones Empty Text",empty,"Your journey's endings will appear here when their requirements are met.",ref top,38);
                FinishRow(empty,top+18);
            }
        }

        private void RunScenarioCommand(Func<string,bool> command,string success)
        {
            if(_lastCommandFrame==Time.frameCount)return;_lastCommandFrame=Time.frameCount;
            if(!command(Guid.NewGuid().ToString("N"))){SetStatus(_session.LastError);return;}
            Show(_challenges);SetStatus(success);_changed?.Invoke();
        }
        private void BuildJob(RealmQuest job, ref int index)
        {
            var row=Row("JournalJob_"+job.Id,index++,1);float top=18;
            bool active=_session.IsLocalJobActive(job), tracked=_session.IsTrackingLocalJob(job);
            RowText("Job Title",row,job.Title,ref top,42,true);
            RowText("Job Detail",row,job.Summary,ref top,38);
            void ActionButton(string caption,Func<bool> change)
            {
                var button=CloneButton(caption,row,caption,_theme,0,0,1,1,()=>
                {
                    if (!change()) { SetStatus(_session.LastError); return; }
                    Show(false); _changed?.Invoke();
                },false,38);
                PlaceRow((RectTransform)button.transform,top,144);top+=162;
            }
            ActionButton(tracked?"Follow the main story":active?"Track job":"Find the giver",()=>_session.TryTrackLocalJob(job.Id,!tracked));
            if(active)ActionButton("Abandon job",()=>_session.TryAbandonLocalJob(job.Id));
            FinishRow(row,top+18);
        }
        private void RowText(string name,RectTransform parent,string value,ref float top,int size,bool heading=false)
        {
            var text=CloneText(name,parent,value,_theme,.035f,0,.965f,1,size,heading);
            text.alignment=TextAnchor.UpperLeft;text.resizeTextForBestFit=false;
            Canvas.ForceUpdateCanvases();float height=Mathf.Max(size*1.3f,text.preferredHeight+8);
            PlaceRow(text.rectTransform,top,height);top+=height+8;
        }
        private static void PlaceRow(RectTransform rect,float top,float height)
        {
            rect.anchorMin=new Vector2(.035f,1);rect.anchorMax=new Vector2(.965f,1);rect.pivot=new Vector2(.5f,1);
            rect.anchoredPosition=new Vector2(0,-top);rect.sizeDelta=new Vector2(0,height);
        }
        private void FinishRow(RectTransform rect,float height){rect.sizeDelta=new Vector2(0,height);_rowTop+=height+14;}
        /// <summary>Replays only earned dialogue choices from this save; browsing never resolves an activity.</summary>
        public void ShowEvidence(string questId)
        {
            if(!IsOpen||string.IsNullOrEmpty(questId)||_session.ScenariosEnabled)return;
            RealmQuest quest=null;foreach(var candidate in _catalog.Quests)if(candidate!=null&&candidate.Id==questId){quest=candidate;break;}
            if(quest==null)return;
            _building=true;_panel.SetMaximumLogicalHeight(0);
            if(_evidenceQuestId==null)
            {
                _questScrollPosition=_challenges?1:_entries.verticalNormalizedPosition;
                _tabScroll[TabIndex]=_questScrollPosition;
            }
            _evidenceQuestId=quest.Id;CommerceUi.Clear(_list);float top=0;
            var back=CloneButton("Journal Evidence Back",_list,"Back to tales",_theme,0,0,1,1,_panel.Back,false,42);
            CommerceUi.GridCell((RectTransform)back.transform,0,1,990,144,16);top=160;
            var summary=CloneSurface("Journal Quest Details",_list,_theme).rectTransform;
            CommerceUi.GridCell(summary,0,1,990,1,16);summary.anchoredPosition=new Vector2(0,-top);float summaryTop=18;
            RowText("Full Quest Title",summary,quest.Title,ref summaryTop,42,true);
            RowText("Full Quest Summary",summary,quest.Summary,ref summaryTop,40);
            summary.sizeDelta=new Vector2(0,summaryTop+18);top+=summaryTop+34;
            int count=0;
            foreach(var id in quest.ActivityIds)
            {
                // A choice flag on an unfinished activity is insufficient to reveal its response.
                if(!_session.IsAdventureComplete(id))continue;
                var activity=_catalog.FindActivity(id);if(activity==null)continue;
                AdventureChoice chosen=null;
                foreach(var choice in activity.Choices)if(choice!=null&&_session.Progress.HasStoryFlag(AdventureFlags.Choice(activity.Id,choice.Id))){chosen=choice;break;}
                string response=chosen!=null?chosen.Response:"You finished this part of the tale, but the words from it were not kept.";
                string caption=chosen!=null?chosen.Caption:"A discovery you made";
                var rect=CloneSurface("JournalEvidenceEntry_"+activity.Id,_list,_theme).rectTransform;CommerceUi.GridCell(rect,0,1,990,260,16);rect.anchoredPosition=new Vector2(0,-top);
                float entryTop=18;
                RowText("Evidence Activity Title",rect,activity.Title,ref entryTop,42,true);
                RowText("Recorded Choice",rect,caption,ref entryTop,36,true);
                RowText("Saved Choice Response",rect,response??string.Empty,ref entryTop,40);
                float height=entryTop+18;rect.sizeDelta=new Vector2(0,height);
                top+=height+16;count++;
            }
            if(count==0)
            {
                var empty=CloneText("No Saved Evidence",_list,"Nothing has been written down for this tale yet. What you discover and decide will be kept here.",_theme,0,0,1,1,38);
                CommerceUi.GridCell(empty.rectTransform,0,1,990,230,16);empty.rectTransform.anchoredPosition=new Vector2(0,-top);top+=246;
            }
            _list.sizeDelta=new Vector2(0,Mathf.Max(1,top));SetStatus(string.Empty);
            Canvas.ForceUpdateCanvases();_entries.StopMovement();_entries.verticalNormalizedPosition=1;_panel.Ready();CommerceUi.Focus(back);
            _building=false;_settlePasses=2;ReflowRows(true);
        }
        private bool BackFromEvidence()
        {
            if(_evidenceQuestId==null)return false;
            string questId=_evidenceQuestId;Show(false);SetStatus(string.Empty);
            Canvas.ForceUpdateCanvases();_entries.StopMovement();_entries.verticalNormalizedPosition=_questScrollPosition;
            foreach(var button in _list.GetComponentsInChildren<Button>())if(button.name=="JournalEvidence_"+questId){CommerceUi.Focus(button);CommerceUi.Reveal(_entries,button.gameObject);break;}
            return true;
        }
        private RectTransform Row(string name,int index,float height)
        {
            var face=CloneSurface(name,_list,_theme);CommerceUi.GridCell(face.rectTransform,0,1,990,height,16);
            face.rectTransform.anchoredPosition=new Vector2(0,-_rowTop);
            if(height>1)_rowTop+=height+14;return face.rectTransform;
        }
        private void BuildChallenges(ref int index)
        {
            if (!_session.ExplorationContent)
            {
                var face = Row("Endless Adventure State", index++, 1);
                float top = 18;
                RowText("Postgame Requirement", face, "Endless Adventure", ref top, 42, true);
                string detail = _session.IsPostgameAdventureActive
                    ? "Travel through the Atlas or passages. Convergences renew battles, Divine discoveries, and treasure."
                    : _session.IsPostgameAdventureAvailable
                        ? "Enter Origin Realm through the Adventure Atlas or the passage in Eclipse Eternum."
                        : "Finish each world's main objectives and defeat its boss. After Eclipse Eternum, the passage to Origin Realm opens.";
                RowText("Postgame Gate Detail", face, detail, ref top, 38);
                FinishRow(face, top + 18);
                if (_session.IsPostgameAdventureActive)
                {
                    var mastery = Row("Origin Champion Mastery", index++, 1);
                    float masteryTop = 18;
                    RowText("Origin Mastery Title", mastery, "Origin Champion Mastery", ref masteryTop, 42, true);
                    string progress = _session.OriginChampionConditionsMastered + "/" + _session.OriginChampionConditionCount;
                    RowText("Origin Mastery Progress", mastery, "Win under every Champion condition · " + progress, ref masteryTop, 38);
                    int kits = GameBalance.Current.OriginChampionMasteryKitReward;
                    var kit = _commerce?.FindItem(ItemIds.FieldRecoveryKit);
                    if (kits > 0 && kit != null)
                    {
                        string item = kit.DisplayName + " ×" + kits;
                        RowText("Origin Mastery Reward", mastery, _session.HasOriginChampionMastery ? item + " earned" : "Earn " + item,
                            ref masteryTop, 38);
                    }
                    FinishRow(mastery, masteryTop + 18);
                }
            }
            else if(!_session.PostgameUnlocked)
            {
                var face=Row("Postgame Earned Gate",index++,1);float top=18;
                RowText("Postgame Requirement",face,"Concord awaits",ref top,42,true);
                RowText("Postgame Gate Detail",face,"Calm the Guardians, restore the Falling Star in Astral Reverie and celebrate at Home to open champion rematches, capture investigations and the Battle Tower.",ref top,38);
                FinishRow(face,top+18);
                if(_session.CanBeginEpilogue(_catalog))
                {
                    var epilogue=Row("Home Epilogue",index++,1);top=18;
                    RowText("Epilogue Invitation",epilogue,"The star is restored. Your companions have a final story to share at Home.",ref top,40,true);
                    var action=CloneButton("Complete Home Epilogue",epilogue,"Gather at Home",_theme,0,0,1,1,CompleteEpilogue,true,42);
                    PlaceRow((RectTransform)action.transform,top,144);FinishRow(epilogue,top+162);
                }
            }
            else
            {
                foreach(var challenge in _catalog.Challenges)
                {
                    if(challenge==null)continue;var current=challenge;bool done=_session.IsAdventureComplete(challenge.Id),ready=true;
                    foreach(var flag in challenge.RequiredFlags)ready&=_session.Progress.HasStoryFlag(flag);
                    var face=Row("JournalChallenge_"+challenge.Id,index++,1);float top=18;
                    RowText("Challenge Title",face,challenge.Title+(done?" \u00b7 Completed":""),ref top,42,true);
                    RowText("Challenge Description",face,challenge.Description,ref top,38);
                    var begin=CloneButton("BeginChallenge_"+challenge.Id,face,done?"Rematch":ready?"Begin challenge":"Complete its investigations first",_theme,0,0,1,1,()=>_launch?.Invoke(current),true,42);begin.interactable=ready;
                    PlaceRow((RectTransform)begin.transform,top,144);FinishRow(face,top+162);
                }
            }
            BuildCodexRewards(ref index);
        }
        private void BuildCodexRewards(ref int index)
        {
            var reward=Row("Owned Codex Milestones",index++,1);float rewardTop=18;
            RowText("Codex Rewards Title",reward,"Bonded Codex milestones",ref rewardTop,42,true);
            int owned=_session.GetOwnedMonsters(_starter,_monsters).Count;
            RowText("Codex Rewards Progress",reward,owned+" families bonded",ref rewardTop,36);
            bool claimable=false;int nextMilestone=0;foreach(var milestone in CodexMilestones.ForCatalog(_monsters))
                if(!_session.Progress.HasCommerceClaim(milestone.ClaimId)){if(owned>=milestone.RequiredOwned)claimable=true;else if(nextMilestone==0||milestone.RequiredOwned<nextMilestone)nextMilestone=milestone.RequiredOwned;}
            var claim=CloneButton("Claim Codex Milestones",reward,claimable?"Claim rewards":nextMilestone>0?"Next reward: "+nextMilestone+" bonded":"All rewards claimed",_theme,0,0,1,1,ClaimCodex,true,42);
            claim.interactable=claimable;PlaceRow((RectTransform)claim.transform,rewardTop,144);FinishRow(reward,rewardTop+162);
        }
        private void CompleteEpilogue()
        {
            if(_lastCommandFrame==Time.frameCount)return;_lastCommandFrame=Time.frameCount;
            if(!_atHome){Close();_goHome?.Invoke();return;}
            Close();_epilogue?.Invoke();
        }
        private void ClaimCodex()
        {
            if(_lastCommandFrame==Time.frameCount)return;_lastCommandFrame=Time.frameCount;
            bool ok=_session.TryClaimCodexRewards(_commerce,_starter,_monsters,Guid.NewGuid().ToString("N"));
            if(ok){float position=_entries.verticalNormalizedPosition;Show(true);_entries.verticalNormalizedPosition=position;SetStatus("Codex rewards claimed.");}else SetStatus(_session.LastError);
            _changed?.Invoke();
        }
        private void SetStatus(string message)
        {
            if(_status==null)return;_status.text=message??string.Empty;
            bool visible=!string.IsNullOrEmpty(message);_status.gameObject.SetActive(visible);
            float height=0;
            if(visible)
            {
                _status.resizeTextForBestFit=false;Canvas.ForceUpdateCanvases();height=_status.preferredHeight+12;
                _status.rectTransform.anchorMin=new Vector2(.015f,0);_status.rectTransform.anchorMax=new Vector2(.985f,0);
                _status.rectTransform.pivot=new Vector2(.5f,0);_status.rectTransform.anchoredPosition=Vector2.zero;_status.rectTransform.sizeDelta=new Vector2(0,height);
            }
            if(_entries!=null){var rect=(RectTransform)_entries.transform;rect.offsetMin=new Vector2(rect.offsetMin.x,height);}
        }
        private static float MeasuredHeight(Text text,float width)
        {
            var settings=text.GetGenerationSettings(new Vector2(Mathf.Max(1,width),0));
            return Mathf.Max(text.fontSize*1.35f,text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text,settings)/text.pixelsPerUnit+12);
        }
        private void ReflowRows(bool force)
        {
            if(!IsOpen||_list==null||_entries==null||_building||_measuring)return;
            float width=_list.rect.width;Vector2 viewport=_entries.viewport.rect.size;
            if(width<=1)return;
            if(!force&&!_fontMetricsDirty&&_settlePasses<=0&&Mathf.Abs(width-_measuredWidth)<.1f&&viewport==_measuredViewport)return;
            _measuring=true;float position=_entries.verticalNormalizedPosition;
            try
            {
                Canvas.ForceUpdateCanvases();float top=0;
                foreach(RectTransform row in _list)
                {
                    if(!row.gameObject.activeSelf)continue;
                    float height;
                    if(row.GetComponent<Button>()!=null)height=144;
                    else if(row.TryGetComponent<Text>(out var standalone))height=MeasuredHeight(standalone,width);
                    else
                    {
                        float rowTop=18;
                        foreach(Transform child in row)
                        {
                            if(!child.gameObject.activeSelf)continue;
                            if(child.TryGetComponent<Text>(out var text))
                            {
                                float textHeight=MeasuredHeight(text,width*.93f);
                                PlaceRow(text.rectTransform,rowTop,textHeight);rowTop+=textHeight+8;
                            }
                            else if(child.TryGetComponent<Button>(out var action)){PlaceRow((RectTransform)action.transform,rowTop,144);rowTop+=162;}
                        }
                        height=rowTop+18;
                    }
                    row.anchoredPosition=new Vector2(0,-top);row.sizeDelta=new Vector2(0,height);top+=height+14;
                }
                _list.sizeDelta=new Vector2(0,Mathf.Max(1,top));
                var frame = (RectTransform)_panel.Body.parent;
                _panel.SetMaximumLogicalHeight(top + frame.rect.height - viewport.y + 24f);
                Canvas.ForceUpdateCanvases();
                _entries.StopMovement();_entries.verticalNormalizedPosition=position;
                _measuredWidth=_list.rect.width;_measuredViewport=_entries.viewport.rect.size;_fontMetricsDirty=false;
                if(_settlePasses>0)_settlePasses--;_panel.PreserveRestoredScroll();
            }
            finally{_measuring=false;}
        }
        private void LateUpdate()
        {
            if(!IsOpen)return;ReflowRows(false);if(EventSystem.current==null)return;
            var selected=EventSystem.current.currentSelectedGameObject;
            if(selected!=null&&selected.transform.IsChildOf(_panel.Body))_resumeFocusName=selected.name;
        }
        public void ShowCommandError(string error)=>SetStatus(error);
        public void Close()=>_panel?.Close();
    }
}
