using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Shared field journal and companion detail, including equipped-party management.</summary>
    public sealed partial class MonsterCodexView : MonoBehaviour, ICancelHandler
    {
        [SerializeField] private MonsterDefinition[] _catalog=Array.Empty<MonsterDefinition>();
        [SerializeField] private MapDefinition[] _maps=Array.Empty<MapDefinition>();
        [SerializeField] private RectTransform _frame;
        [SerializeField] private GameObject _library, _detail;
        [SerializeField] private CanvasGroup _surface;
        [SerializeField] private InputField _search;
        [SerializeField] private Dropdown _element, _discovery;
        [SerializeField] private Button _filterToggle;
        [SerializeField] private GameObject _filterPanel;
        [SerializeField] private MonsterCodexCard[] _cards=Array.Empty<MonsterCodexCard>();
        [SerializeField] private Text _progress, _pageLabel, _empty, _resultLabel;
        [SerializeField] private RectTransform _progressFill;
        [SerializeField] private Button _close, _clear, _previous, _next, _detailBack, _backArt, _overview, _skillsTab, _readMore;
        [SerializeField] private Button[] _forms=Array.Empty<Button>();
        [SerializeField] private Image _monsterArt;
        [SerializeField] private Text _detailTitle, _detailElement, _formLabel, _detailBody;
        [SerializeField] private ScrollRect _detailScroll, _monsterScroll;
        [SerializeField] private RectTransform _equippedRoot;
        [SerializeField] private Text _stats, _equippedLabel;
        [SerializeField] private SkillCardPanel[] _equippedPanels=Array.Empty<SkillCardPanel>();
        [SerializeField] private SkillCardPanel[] _skillPanels=Array.Empty<SkillCardPanel>();
        private SkillCardPanel[] _expandedSkillPanels;
        private SkillCardPanel[] SkillPanels => _expandedSkillPanels ?? _skillPanels;
        [SerializeField] private ProgressionCelebrationGraphic _runes;
        [SerializeField] private Sprite[] _sprites=Array.Empty<Sprite>();
        [SerializeField] private Rect[] _visibleRects=Array.Empty<Rect>();
        private readonly Dictionary<Sprite,Rect> _bounds=new Dictionary<Sprite,Rect>();
        private readonly List<KeyValuePair<Button,UnityAction>> _listeners=new List<KeyValuePair<Button,UnityAction>>();
        private MonsterCodexIndex _index;
        private IReadOnlyList<MonsterCodexEntry> _results=Array.Empty<MonsterCodexEntry>();
        private MonsterCodexEntry _entry;
        private Action _closed;
        private Action<string> _train;
        private bool _directDetail;
        private Button _returnCard;
        private int _form,_cancelFrame=-1;
        private Vector2 _libraryOffset;
        private GameObject _lastFocus;
        private bool _back,_popupWasOpen,_filtersOpen;
        [SerializeField] private bool _gilded;
        private Vector2 _lastSize;
        private Rect _lastSafe;
        private Vector2 _lastDisplay;
        private Canvas _layoutCanvas;
        private CommerceHost _commerceHost;
        private Text _skillLibraryLabel;
        [SerializeField] private RectTransform _statsGrid, _monsterFieldNotesPanel, _familyStoryPanel, _monsterHabitatPanel;
        [SerializeField] private Text _familyStory, _monsterHabitat;
        [SerializeField] private Image _familyStoryArt, _monsterHabitatArt;
        [SerializeField] private Sprite[] _familyStorySkins=Array.Empty<Sprite>();
        [SerializeField] private Text[] _statValues=new Text[4];
        [SerializeField] private float _monsterStatsGridHeight=140f, _monsterFieldNotesPadding=24f;
        [SerializeField] private GameObject _monsterPresentation;
        [SerializeField] private Image _monsterHeroBackground;
        [SerializeField] private Sprite[] _monsterHeroBackgrounds=Array.Empty<Sprite>();
        [Tooltip("Center of the painted floor circle, measured from the bottom left of the elemental artwork.")]
        [SerializeField] private Vector2 _elementCircleCenter = new Vector2(.5f, .22f);
        [Tooltip("Center of the floor circle in the undiscovered monster's terrace artwork.")]
        [SerializeField] private Vector2 _terraceCircleCenter = new Vector2(.5f, .57f);
        [SerializeField] private Image _monsterElementIcon;
        [SerializeField] private Sprite[] _monsterElementIcons=Array.Empty<Sprite>();
        [SerializeField] private RectTransform _monsterHpFill;
        [SerializeField] private Text _monsterHpValue;
        [SerializeField] private RectTransform _monsterTabs;
        [SerializeField] private float _monsterTabHeight=124f, _monsterTabWidthFraction=.96f;
        [SerializeField] private Button[] _monsterTabButtons=Array.Empty<Button>();
        [SerializeField] private GameObject[] _monsterTabIndicators=Array.Empty<GameObject>();
        [SerializeField] private Image[] _monsterTabIcons=Array.Empty<Image>();
        [SerializeField] private Text[] _monsterTabLabels=Array.Empty<Text>();
        [SerializeField] private Color _monsterTabSelectedColor=new Color(.96f,.89f,.68f),_monsterTabUnselectedColor=new Color(.063f,.173f,.188f);
        [SerializeField] private bool _monsterTabStyleAuthored;
        [SerializeField] private RectTransform _monsterGrowth;
        [SerializeField] private Text _monsterGrowthPoints;
        [SerializeField] private bool _monsterCompactGrowthPoints;
        [SerializeField] private Text[] _monsterGrowthValues=Array.Empty<Text>();
        [SerializeField] private Button[] _monsterGrowthButtons=Array.Empty<Button>();
        [SerializeField] private RectTransform _monsterHeroSlot,_monsterHpBar;
        [SerializeField] private Sprite _unknownHeroBackground;
        [SerializeField] private Image[] _monsterFormArt=Array.Empty<Image>();
        [SerializeField] private Text _monsterSkillNotice, _monsterElementMatchups;
        private SkillStatIcon _noticePassiveEffect, _noticeConditionEffect;
        private WorldSession _monsterSession;
        private string _monsterStarter,_pendingMonsterSkill;
        private int _monsterTab;
        private Vector2 _detailArtGround = new Vector2(540f, 1115f);
        private Vector2 _detailArtMaximum = new Vector2(440f, 420f);
        public bool IsOpen { get; private set; }
        public bool IsDetailOpen=>IsOpen&&_detail!=null&&_detail.activeSelf;
        internal bool IsOwnedLibraryOpen => IsOpen && !IsDetailOpen && _ownedLibrary;
        public int ResultCount=>_results.Count;
        public int PageCount=>1;
        public RectTransform LibraryRoot=>_library!=null?(RectTransform)_library.transform:null;
        public RectTransform DetailRoot=>_detail!=null?(RectTransform)_detail.transform:null;
        public RectTransform Frame=>_frame;

        private void OnEnable()
        {
            Listen(_close,DismissCodex);Listen(_clear,ClearFilters);
            Listen(_allMonstersTab,()=>SelectLibraryTab(LibraryTab.Wild));Listen(_ownedMonstersTab,ShowOwnedLibrary);
            Listen(_divineMonstersTab,ShowDivineLibrary);
            Listen(_partyToggle,TogglePartyMember);
            BindPartyOverview();
            Listen(_wakeDetail,WakeDetailMonster);Listen(_leadDetail,MakeDetailLead);
            Listen(_collectionRemoveButton,RequestCollectionRemoval);Listen(_removeConfirmButton,ConfirmCollectionRemoval);Listen(_removeCancelButton,CancelCollectionRemoval);
            Listen(_filterToggle,()=>SetFiltersOpen(!_filtersOpen));
            Listen(_detailBack,BackToLibrary);Listen(_backArt,()=>{_back=!_back;RefreshDetail();PlayFormChange();});
            Listen(_overview,()=>SetTab(false));Listen(_skillsTab,Train);
            for(int i=0;i<_monsterTabButtons.Length;i++){int tab=i;Listen(_monsterTabButtons[i],()=>ShowMonsterTab(tab));}
            for(int i=0;i<_monsterGrowthButtons.Length;i++){MonsterStat stat=(MonsterStat)i;Listen(_monsterGrowthButtons[i],()=>AllocateMonsterStat(stat));}
            for(int i=0;i<SkillPanels.Length;i++)BindSkillPanel(SkillPanels[i],i);
            for(int i=0;i<_equippedPanels.Length;i++){int slot=i;if(_equippedPanels[i]!=null)Listen(_equippedPanels[i].GetComponent<Button>(),()=>EquipMonsterSkill(slot));}
            Listen(_readMore,AdvanceReading);
            for(int i=0;i<_forms.Length;i++){int form=i;Listen(_forms[i],()=>SelectForm(form));}
            if(_search!=null)_search.onValueChanged.AddListener(SearchChanged);
            if(_search!=null)_search.onEndEdit.AddListener(SearchEnded);
            if(_element!=null)_element.onValueChanged.AddListener(FilterChanged);
            if(_discovery!=null)_discovery.onValueChanged.AddListener(FilterChanged);
            if(_bounds.Count==0)for(int i=0;i<Math.Min(_sprites.Length,_visibleRects.Length);i++)if(_sprites[i]!=null)_bounds[_sprites[i]]=_visibleRects[i];
            ApplyLayout();
        }
        private void OnDisable()
        {
            EndSighting();
            ClosePartyExchange();
            EndPartyTravel();
            ResetSkillLearning();
            if(_removeConfirmRoot!=null)_removeConfirmRoot.SetActive(false);
            _pendingRemoval=null;
            StopFormChange();
            foreach(var pair in _listeners)if(pair.Key!=null)pair.Key.onClick.RemoveListener(pair.Value);_listeners.Clear();
            if(_search!=null)_search.onValueChanged.RemoveListener(SearchChanged);
            if(_search!=null)_search.onEndEdit.RemoveListener(SearchEnded);
            if(_element!=null)_element.onValueChanged.RemoveListener(FilterChanged);
            if(_discovery!=null)_discovery.onValueChanged.RemoveListener(FilterChanged);
            StopAllCoroutines();_gridTransition=null;if(_gridFade!=null)_gridFade.alpha=1f;
            if(!IsOpen)return;
            IsOpen=false;Action callback=_closed;_closed=null;callback?.Invoke();
        }
        public void Open(WorldSession session,string starterId,Action closed,Action<string> train=null)
        {
            OpenJournal(session,starterId,closed,train);
            PresentNewSighting();
        }
        private void OpenJournal(WorldSession session,string starterId,Action closed,Action<string> train)
        {
            ResetSkillLearning();
            if(_removeConfirmRoot!=null)_removeConfirmRoot.SetActive(false);
            _pendingRemoval=null;SetLibraryPartyNotice(string.Empty);
            _monsterSession=session;_recoveryRevision=session?.RecoveryRevision??0;_monsterStarter=starterId;_monsterTab=0;
            _libraryTab=LibraryTab.Wild;
            _index=new MonsterCodexIndex(_catalog,_maps,session?.Progress,starterId);
            _train=train;_directDetail=false;
            _closed=closed;IsOpen=true;_entry=null;_popupWasOpen=false;_lastFocus=null;_returnCard=null;
            gameObject.SetActive(true);_library.SetActive(true);_detail.SetActive(false);
            _filtersOpen=false;if(_filterPanel!=null)_filterPanel.SetActive(false);
            _search.SetTextWithoutNotify(string.Empty);_element.SetValueWithoutNotify(0);_discovery.SetValueWithoutNotify(0);
            RefreshResults();ApplyLayout();FocusFirst();
        }
        public bool OpenDetail(WorldSession session,string starterId,string monsterId,Action closed,Action<string> train=null)
        {
            OpenJournal(session,starterId,closed,train);
            foreach(var entry in _index.Entries)if(entry.Id==monsterId){_directDetail=true;OpenEntry(entry);return true;}
            Close();return false;
        }
        private void Train()
        {
            if(_entry==null||!_entry.CanInspect)return;
            ShowMonsterTab(1);
        }
        public void Close()
        {
            if(!IsOpen)return;
            ResetSkillLearning();
            if(_removeConfirmRoot!=null)_removeConfirmRoot.SetActive(false);
            _pendingRemoval=null;
            IsOpen=false;Action callback=_closed;_closed=null;
            gameObject.SetActive(false);callback?.Invoke();
        }
        private void DismissCodex() => AevarethCardEntrance.Dismiss(this, Close);

        private Coroutine _gridTransition;
        private void FadeResults()
        {
            if (_gridFade == null || !Application.isPlaying || !_library.activeInHierarchy) return;
            if (_gridTransition != null) StopCoroutine(_gridTransition);
            _gridFade.alpha = 1f;
            if (!AevarethUiPreferences.ReducedMotion) _gridTransition = StartCoroutine(FadeGrid());
        }

        private IEnumerator FadeGrid()
        {
            float seconds = AevarethUiRuntime.ResolveTheme()?.MotionDuration ?? .14f;
            for (float age = 0f; age < seconds && !AevarethUiPreferences.ReducedMotion; age += Time.unscaledDeltaTime)
            {
                _gridFade.alpha = Mathf.Lerp(.56f, 1f, AevarethMotion.EaseOutCubic(age / seconds));
                yield return null;
            }
            _gridFade.alpha = 1f;
            _gridTransition = null;
        }
        private void Listen(Button button,UnityAction action)
        {if(button==null)return;button.onClick.AddListener(action);_listeners.Add(new KeyValuePair<Button,UnityAction>(button,action));}
        private void BindSkillPanel(SkillCardPanel panel, int index)
        {
            if (panel != null) Listen(panel.GetComponent<Button>(), () => ChooseMonsterSkill(index));
        }
        private void AdvanceReading()
        {
            if(_detailScroll==null||_detailScroll.content==null||_detailScroll.viewport==null)return;
            _detailScroll.StopMovement();
            float overflow=Mathf.Max(0,_detailScroll.content.rect.height-_detailScroll.viewport.rect.height);
            float page=Mathf.Max(1,_detailScroll.viewport.rect.height-40);
            float previous=_detailScroll.verticalNormalizedPosition;
            _detailScroll.verticalNormalizedPosition=_detailScroll.verticalNormalizedPosition<.001f?1:
                Mathf.Max(0,_detailScroll.verticalNormalizedPosition-page/Mathf.Max(1,overflow));
            if(overflow>0&&!Mathf.Approximately(previous,_detailScroll.verticalNormalizedPosition))AevarethUiRuntime.PlayCue("sfx_ui_page_turn");
        }
        private void SearchChanged(string _) { RefreshResults(); FadeResults(); }
        private void SearchEnded(string _)
        {
            if(!IsOpen||EventSystem.current==null)return;
            var input=EventSystem.current.currentInputModule as InputSystemUIInputModule;
            // InputField handles Escape before the parent's LateUpdate. Consume that same Cancel.
            if(input?.cancel?.action!=null&&input.cancel.action.WasPerformedThisFrame())
            {_cancelFrame=Time.frameCount;FocusFirst();}
        }
        private void FilterChanged(int _) { RefreshResults(); FadeResults(); }
        private void ClearFilters()
        { SetFilter(string.Empty,-1,CodexDiscovery.All);FocusFirst(); }
        private void SetFiltersOpen(bool open)
        {
            _filtersOpen=open;
            if(!open){_element.Hide();_discovery.Hide();}
            if(_filterPanel!=null)_filterPanel.SetActive(open);
            FadeResults();
            if(_frame!=null)LayoutLibrary(_frame.rect.size);
            ConfigureNavigation();
            Select(open?(Selectable)_element:_filterToggle);
            _lastFocus=EventSystem.current!=null?EventSystem.current.currentSelectedGameObject:null;
        }
        public void SetFilter(string search,int element,CodexDiscovery discovery)
        { _search.SetTextWithoutNotify(search??string.Empty);_element.SetValueWithoutNotify(Mathf.Clamp(element+1,0,Elements.All.Count));_discovery.SetValueWithoutNotify((int)discovery);RefreshResults(); }
        public void SelectForm(int index)
        {
            if(_entry==null||!_entry.CanInspect)return;
            int next=Mathf.Clamp(index,0,_entry.Forms.Count-1);
            bool changed=_form!=next||_back;
            if (!ShowsEvolution) ShowMonsterTab(0);
            _form=next;_back=false;RefreshDetail();if(changed)PlayFormChange();
        }
        public void SetTab(bool skills)
        {ShowMonsterTab(skills?1:0);}
        private void RefreshResults()
        {
            if(_index==null)return;
            EndSighting();
            EndPartyTravel();
            bool divineLibrary=_libraryTab==LibraryTab.Divine;
            var queried=_index.Query(_search.text,_element.value-1,(CodexDiscovery)_discovery.value);
            if(_ownedLibrary)
            {
                var equipped=EquippedIds();
                _results=queried.Where(entry=>entry.Owned&&!equipped.Contains(entry.Id)).ToArray();
            }
            else
            {
                var kind=divineLibrary?MonsterKind.Divine:MonsterKind.Wild;
                _results=queried.Where(entry=>entry.Monster.Kind==kind).ToArray();
            }
            var families = _index.Entries.Where(entry => entry.Monster.Kind == (divineLibrary ? MonsterKind.Divine : MonsterKind.Wild));
            int total = families.Count(), discovered = families.Count(entry => entry.Discovered);
            _progress.text = _ownedLibrary ? _index.OwnedCount + " owned" : discovered + " / " + total + " discovered";
            if (_progressFill != null)
            {
                _progressFill.parent.gameObject.SetActive(!_ownedLibrary);
                _progressFill.anchorMax = new Vector2(total > 0 ? (float)discovered / total : 0f, 1f);
            }
            EnsureCardCapacity(_results.Count);
            RefreshPartyOverview();
            for(int i=0;i<_cards.Length;i++)
            {
                bool visible=i<_results.Count;_cards[i].gameObject.SetActive(visible);
                if(!visible){_cards[i].Unbind(i);continue;}
                MonsterCodexEntry entry=_results[i];_cards[i].Bind(entry,OpenEntry);
                RefreshLibraryPartyRecovery(_cards[i],entry);
                _cards[i].SetPartyActions(entry,_ownedLibrary&&entry.Owned,WakeReserve,EquipReserve);
                _cards[i].SetSelected(_entry!=null&&_entry.Id==entry.Id,!_ownedLibrary);
            }
            _empty.gameObject.SetActive(_results.Count==0);
            if(_pageLabel!=null)_pageLabel.gameObject.SetActive(false);
            if(_previous!=null)_previous.gameObject.SetActive(false);
            if(_next!=null)_next.gameObject.SetActive(false);
            _resultLabel.text=_results.Count+" field entr"+(_results.Count==1?"y":"ies")+" \u00b7 select a creature to inspect";
            UpdateLibraryTabs();
            if (_clear != null) _clear.gameObject.SetActive(_search.text.Length > 0 || _element.value > 0 || _discovery.value > 0);
            if(_frame!=null)LayoutLibrary(_frame.rect.size);
            if(_monsterScroll!=null){_monsterScroll.StopMovement();_monsterScroll.verticalNormalizedPosition=1;}
            ConfigureNavigation();
        }
        private void EnsureCardCapacity(int count)
        {
            if (_cards == null || _cards.Length == 0 || _cards.Length >= count || _cards[0] == null) return;
            var template = _cards[0];
            int previous = _cards.Length;
            Array.Resize(ref _cards, count);
            for (int i = previous; i < count; i++)
            {
                var card = Instantiate(template, template.transform.parent, false);
                card.Unbind(i);
                card.gameObject.SetActive(false);
                _cards[i] = card;
            }
        }
        private void OpenEntry(MonsterCodexEntry entry)
        {
            EndSighting();
            bool changed=!IsDetailOpen||_entry==null||_entry.Id!=entry.Id;
            if(_partyNotice!=null)_partyNotice.text=string.Empty;
            ResetSkillLearning();
            StopFormChange();
            _entry=entry;_form=0;_back=false;_returnCard=null;_monsterTab=0;
            if(entry.Owned)for(int i=0;i<entry.Forms.Count;i++)if(entry.Forms[i].Stage==entry.CompanionStage){_form=i;break;}
            foreach(var card in _cards)
            {
                bool selected=card.gameObject.activeSelf&&card.gameObject.name=="CodexEntry_"+entry.Id;
                card.SetSelected(selected);if(selected)_returnCard=card.Button;
            }
            if(_monsterScroll!=null){_monsterScroll.StopMovement();_libraryOffset=_monsterScroll.content.anchoredPosition;}
            _library.SetActive(false);_detail.SetActive(true);RefreshDetail();ConfigureNavigation();
            if(_detailScroll!=null){Canvas.ForceUpdateCanvases();_detailScroll.StopMovement();_detailScroll.verticalNormalizedPosition=1;}
            Select(_detailBack);_lastFocus=_detailBack!=null?_detailBack.gameObject:null;
            
            if(changed)AevarethUiRuntime.PlayCue("sfx_ui_page_turn");
        }
        public void BackToLibrary()
        {
            if(_directDetail){DismissCodex();return;}
            bool changed=IsDetailOpen;
            ResetSkillLearning();
            _detail.SetActive(false);_library.SetActive(true);_cancelFrame=Time.frameCount;
            RefreshResults();
            ConfigureNavigation();
            if(_monsterScroll!=null){Canvas.ForceUpdateCanvases();_monsterScroll.StopMovement();_monsterScroll.content.anchoredPosition=_libraryOffset;}
            var target=PartySlotInspect(_entry?.Id) ?? ReserveCard(_entry?.Id)?.Button ??
                (_returnCard!=null&&_returnCard.gameObject.activeInHierarchy?_returnCard:_cards.Length>0?_cards[0].Button:_close);
            Select(target);_lastFocus=target!=null?target.gameObject:null;
            if(changed){FadeResults();AevarethUiRuntime.PlayCue("sfx_ui_page_turn");}
        }
        private void Art(Image image,Sprite sprite,Vector2 ground,Vector2 maximum)
        {
            if (image == _monsterArt) { ground = _detailArtGround; maximum = _detailArtMaximum; }
            else if (image != null && image.transform.parent is RectTransform card)
            {
                // Fixed text reservations keep short-tablet cards legible. Only the art band flexes.
                ground = new Vector2(card.rect.width * .5f, 92f);
                maximum = new Vector2(card.rect.width * .70f, Mathf.Max(1f, card.rect.height - 150f));
            }
            if(_bounds.Count==0)for(int i=0;i<Math.Min(_sprites.Length,_visibleRects.Length);i++)if(_sprites[i]!=null)_bounds[_sprites[i]]=_visibleRects[i];
            Rect bounds=sprite!=null&&_bounds.TryGetValue(sprite,out Rect value)?value:new Rect(0,0,1,1);
            MonsterSilhouetteLayout.Fit(image, sprite, bounds, ground, maximum,
                image == _monsterArt ? MonsterSizeContext.Detail : MonsterSizeContext.Card);
        }
        public void ApplyLayout()
        {
            if (_frame == null) return;
            if (_layoutCanvas == null) _layoutCanvas = GetComponentInParent<Canvas>();
            Canvas canvas = _layoutCanvas;
            RectTransform parent = _frame.parent as RectTransform;
            if (canvas == null || parent == null) return;
            RectTransform canvasRect = (RectTransform)canvas.transform;
            PortraitResponsiveLayout.GetDisplayBounds(canvas, out Vector2 display, out Rect safe);
            if (display.x <= 0f || display.y <= 0f) return;
            var canvasMetrics = PortraitResponsiveLayout.Calculate(canvasRect.rect.size, display, safe);
            Vector2 localMin = (Vector2)parent.InverseTransformPoint(canvasRect.TransformPoint(canvasRect.rect.min + canvasMetrics.SafeRect.min)) - parent.rect.min;
            Vector2 localMax = (Vector2)parent.InverseTransformPoint(canvasRect.TransformPoint(canvasRect.rect.min + canvasMetrics.SafeRect.max)) - parent.rect.min;
            var metrics = PortraitResponsiveLayout.Calculate(parent.rect.size, parent.rect.size, new Rect(localMin, localMax - localMin));
            PortraitResponsiveLayout.ApplyRoot(_frame, metrics);
            LayoutLibrary(metrics.LogicalSize);
            LayoutDetails(metrics.LogicalSize);
            FitOpenOverlays();
            _lastFocus=null;
            _lastSize = ((RectTransform)transform).rect.size; _lastSafe = safe; _lastDisplay = display;
        }

        private void LayoutLibrary(Vector2 size)
        {
            if(_library==null)return;
            RectTransform root=(RectTransform)_library.transform;PortraitResponsiveLayout.Stretch(root);
            float width=size.x,height=size.y,inner=width-96f;
            if (_gilded) { LayoutGildedLibrary(size); return; }
            LayoutPartyLibraryTabs(width,height-420f,inner,78f);
            // The fixed app header and dock belong to the library, outside both clipped lists.
            CodexPlace(root,"CodexTitle",width*.5f-85f,height-215f,inner-170f,90f);
            CodexPlace(root,"CodexCloseButton",width-116f,height-225f,136f,132f);
            CodexPlace(root,"CodexProgress",width*.5f,height-280f,inner,42f);
            if(_progressFill!=null)_progressFill.parent.gameObject.SetActive(false);
            if(_resultLabel!=null)_resultLabel.gameObject.SetActive(false);
            float searchWidth=inner-216f;
            CodexPlace(root,"CodexSearch",48f+searchWidth*.5f,height-360f,searchWidth,96f);
            CodexPlace(root,"CodexClearSearch",width-204f,height-360f,96f,96f);
            CodexPlace(root,"CodexFilterToggle",width-96f,height-360f,96f,96f);
            CodexPlace(root,"Codex Filter Panel",width*.5f,height-488f,inner,96f);
            if(_filterPanel!=null)
            {
                var filterRoot=(RectTransform)_filterPanel.transform;float filterWidth=(inner-16f)*.5f;
                CodexPlace(filterRoot,"CodexElementFilter",filterWidth*.5f,48f,filterWidth,96f);
                CodexPlace(filterRoot,"CodexDiscoveryFilter",inner-filterWidth*.5f,48f,filterWidth,96f);
            }
            float bottom=200f,top=LayoutOwnedParty(width,height-475f-(_filtersOpen?120f:0f),inner);
            CodexPlace(root,"Codex Monster Scroll",width*.5f,(bottom+top)*.5f,inner,Mathf.Max(1f,top-bottom));
            CodexPlace(root,"CodexEmptyState",width*.5f,(bottom+top)*.5f,inner-40f,220f);
            if(_monsterScroll==null||_monsterScroll.content==null)return;
            float cardWidth=inner-26f,cardHeight=Mathf.Min(400f,cardWidth*.42f),gap=24f;
            float rowHeight=cardHeight+(_ownedLibrary?_collectionActionsHeight:0f);
            SetContentSize(_monsterScroll.content,Mathf.Max(0,_results.Count*(rowHeight+gap)-gap));
            for(int i=0;i<_cards.Length;i++)if(_cards[i]!=null&&_cards[i].gameObject.activeSelf)
            {
                PlaceTop((RectTransform)_cards[i].transform,cardWidth*.5f,i*(rowHeight+gap),cardWidth,cardHeight);
                _cards[i].FitPortrait();
            }
        }
        private void LayoutDetails(Vector2 size)
        {
            if(_detail==null)return;
            if(_monsterPresentation!=null){LayoutMonsterPresentation(size);return;}
            RectTransform root=(RectTransform)_detail.transform;PortraitResponsiveLayout.Stretch(root);
            float width=size.x,height=size.y,inner=width-96f;
            LayoutPartyDetail(width*.64f,height-88f,width*.28f,72f);
            CodexPlace(root,"CodexDetailTitle",width*.5f-58f,height-88f,inner-116f,100f);
            CodexPlace(root,"CodexDetailBack",width-96f,height-88f,132f,132f);
            CodexPlace(root,"CodexDetailElement",width*.5f,height-176f,inner,48f);
            if(_detailScroll==null||_detailScroll.content==null)return;
            var content=_detailScroll.content;
            // One viewport owns the entire detail flow, including the last skill.
            // Existing authored objects and bindings are retained; no scene rewrite is needed.
            string[] sections={"CodexDetailElement","Portrait Disc","Codex Alchemy","CodexMonsterArt","CodexBackArtButton","CodexDetailBody","CodexFormLabel"};
            int sibling=0;
            foreach(string section in sections)
            {
                var node=root.Find(section)??content.Find(section);
                if(node!=null){node.SetParent(content,false);node.SetSiblingIndex(sibling++);}
            }
            foreach(var form in _forms)if(form!=null){form.transform.SetParent(content,false);form.transform.SetSiblingIndex(sibling++);}
            foreach(string section in new[]{"CodexDetailStats","Codex Stats Grid","CodexEquippedLabel","Codex Equipped Skills","CodexSkillLibraryLabel"})
            {
                var node=root.Find(section)??content.Find(section);
                if(node!=null){node.SetParent(content,false);node.SetSiblingIndex(sibling++);}
            }
            var hint=root.Find("CodexReferenceHint");if(hint!=null)hint.gameObject.SetActive(false);
            CodexPlace(root,"Codex Skill Library",width*.5f,(height-176f+32f)*.5f,inner,height-208f);
            var scrollFace=_detailScroll.GetComponent<Image>();if(scrollFace!=null)scrollFace.color=Color.clear;
            Canvas.ForceUpdateCanvases();float rowWidth=content.rect.width;
            if(rowWidth<=1)rowWidth=inner-26f;
            float top=10;
            DetailText(_detailElement,content,rowWidth,ref top,34,TextAnchor.MiddleLeft);
            float artHeight=Mathf.Clamp(height*.36f,360f,720f),artTop=top;
            PlaceTop(content.Find("Portrait Disc") as RectTransform,rowWidth*.5f,artTop,artHeight,artHeight);
            PlaceTop(content.Find("Codex Alchemy") as RectTransform,rowWidth*.5f,artTop+15,artHeight-30,artHeight-30);
            // Art fitting uses coordinates in the content's bottom-left space.
            top+=artHeight+12;
            float artBottomTop=artTop+artHeight;
            if(_backArt!=null&&_backArt.gameObject.activeSelf)
            {
                PlaceTop((RectTransform)_backArt.transform,rowWidth*.5f,top,rowWidth,132);
                top+=148;
            }
            if(_entry==null||!_entry.CanInspect)
                DetailText(_detailBody,content,rowWidth,ref top,38,TextAnchor.UpperLeft);
            if(_entry!=null&&_entry.CanInspect)
            {
                DetailText(_formLabel,content,rowWidth,ref top,34,TextAnchor.MiddleLeft);
                int count=0;foreach(var form in _forms)if(form!=null&&form.gameObject.activeSelf)count++;
                float gap=10,formWidth=(rowWidth-gap*Mathf.Max(0,count-1))/Mathf.Max(1,count);int column=0;
                foreach(var form in _forms)if(form!=null&&form.gameObject.activeSelf)
                    PlaceTop((RectTransform)form.transform,formWidth*.5f+column++*(formWidth+gap),top,formWidth,132);
                if(count>0)top+=148;
                top+=16;
                DetailText(_stats,content,rowWidth,ref top,34,TextAnchor.MiddleLeft);
                if(_statsGrid!=null){PlaceTop(_statsGrid,rowWidth*.5f,top,rowWidth,140);top+=164;}
                DetailText(_detailBody,content,rowWidth,ref top,38,TextAnchor.UpperLeft);
                if(_skillsTab!=null&&_skillsTab.gameObject.activeSelf)
                {
                    _skillsTab.transform.SetParent(content,false);
                    PlaceTop((RectTransform)_skillsTab.transform,rowWidth*.5f,top,rowWidth,132);top+=164;
                }
                DetailText(_equippedLabel,content,rowWidth,ref top,34,TextAnchor.MiddleLeft);
                if(_entry.Owned&&_equippedRoot!=null)
                {
                    int columns=rowWidth>=760?2:1;float cardWidth=(rowWidth-12*(columns-1))/columns;
                    int rows=Mathf.CeilToInt(_equippedPanels.Length/(float)columns);float equippedHeight=0;
                    var rowHeights=new float[rows];
                    for(int i=0;i<_equippedPanels.Length;i++)if(_equippedPanels[i]!=null)
                        rowHeights[i/columns]=Mathf.Max(rowHeights[i/columns],_equippedPanels[i].LayoutArchive(cardWidth,true));
                    for(int row=0;row<rows;row++)equippedHeight+=rowHeights[row]+(row>0?12:0);
                    PlaceTop(_equippedRoot,rowWidth*.5f,top,rowWidth,equippedHeight);
                    float rowTop=0;
                    for(int row=0;row<rows;row++)
                    {
                        for(int columnIndex=0;columnIndex<columns;columnIndex++)
                        {
                            int i=row*columns+columnIndex;if(i>=_equippedPanels.Length||_equippedPanels[i]==null)continue;
                            PlaceTop((RectTransform)_equippedPanels[i].transform,cardWidth*.5f+columnIndex*(cardWidth+12),rowTop,cardWidth,rowHeights[row]);
                        }
                        rowTop+=rowHeights[row]+12;
                    }
                    top+=equippedHeight+16;
                }
                if(_skillLibraryLabel==null)_skillLibraryLabel=content.Find("CodexSkillLibraryLabel")?.GetComponent<Text>();
                DetailText(_skillLibraryLabel,content,rowWidth,ref top,36,TextAnchor.MiddleLeft);
                foreach(var panel in SkillPanels)if(panel!=null&&panel.gameObject.activeSelf)
                {
                    float cardHeight=panel.LayoutArchive(rowWidth);
                    PlaceTop((RectTransform)panel.transform,rowWidth*.5f,top,rowWidth,cardHeight);top+=cardHeight+14;
                }
            }
            SetContentSize(content,top+24);
            _detailScroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            if(_detailScroll.verticalScrollbar!=null)
                _detailScroll.verticalScrollbar.gameObject.SetActive(top+24>_detailScroll.viewport.rect.height+1);
            _detailArtGround=new Vector2(rowWidth*.5f,content.rect.height-artBottomTop+6);
            _detailArtMaximum=new Vector2(rowWidth*.86f,artHeight-12);
            if(_monsterArt!=null&&_monsterArt.sprite!=null){Color tint=_monsterArt.color;Art(_monsterArt,_monsterArt.sprite,_detailArtGround,_detailArtMaximum);_monsterArt.color=tint;}
        }
        private Vector2 PlaceHeroPanel(float width, float height, float heroHeight)
        {
            PortraitResponsiveLayout.Place(_monsterHeroSlot, width * .5f, height - heroHeight * .5f, width, heroHeight);
            var background = _monsterHeroBackground;
            if (background == null || background.sprite == null || _monsterArt == null)
                return new Vector2(width * .5f, height - heroHeight + 32f);
            Vector2 center = background.sprite == _unknownHeroBackground ? _terraceCircleCenter : _elementCircleCenter;
            return MonsterSilhouetteLayout.PaintedPoint(background, center, (RectTransform)_monsterArt.rectTransform.parent);
        }

        private void LayoutMonsterPresentation(Vector2 size)
        {
            var root=(RectTransform)_detail.transform;PortraitResponsiveLayout.Stretch(root);
            PortraitResponsiveLayout.Stretch((RectTransform)_monsterPresentation.transform);
            float width=size.x,height=size.y,inner=width-(_monsterTab==0?64f:96f);
            float heroHeight = Mathf.Min(height * .53f, 1000f);
            float heroBottom = height - heroHeight;
            _detailArtGround = PlaceHeroPanel(width, height, heroHeight);
            Sprite portrait = _monsterArt != null ? _monsterArt.sprite : null;
            Rect body = portrait != null && _bounds.TryGetValue(portrait, out var bounds) ? bounds : new Rect(0f, 0f, 1f, 1f);
            _detailArtMaximum = MonsterStageSizing.BattleReferencePortraitMaximum(
                size, new Vector2(width * .90f, heroHeight * .86f));
            float identityHeight = heroHeight * .26f;
            float identityTop = height - heroHeight * .02f;
            float titleHeight=identityHeight*.60f,metadataHeight=identityHeight*.34f,identityGap=identityHeight*.06f;
            PortraitResponsiveLayout.Place(_detailTitle.rectTransform,width*.5f,identityTop-titleHeight*.5f,width*.58f,titleHeight);
            PortraitResponsiveLayout.Place(_detailElement.rectTransform,width*.5f,identityTop-titleHeight-identityGap-metadataHeight*.5f,width*.58f,metadataHeight);
            if(_monsterElementIcon!=null)
            {
                float iconSize=Mathf.Min(width*.075f,Mathf.Min(100f,identityHeight*.65f));
                PortraitResponsiveLayout.Place(_monsterElementIcon.rectTransform,width*.09f,identityTop-identityHeight*.5f,iconSize,iconSize);
            }
            PortraitResponsiveLayout.Place((RectTransform)_detailBack.transform,width-94f,height-92f,132f,132f);
            if(_backArt!=null)PortraitResponsiveLayout.Place((RectTransform)_backArt.transform,width-78f,heroBottom+82f,104f,104f);
            LayoutPartyDetail(width*.19f,heroBottom+82f,width*.30f,76f);
            PortraitResponsiveLayout.Place(_monsterHpBar,width*.5f,heroBottom-45f,width*.84f,72f);
            float tabTop=heroBottom-(_entry != null && _entry.Owned ? 84f : 8f),tabHeight=Mathf.Max(1f,_monsterTabHeight);
            PortraitResponsiveLayout.Place(_monsterTabs,width*.5f,tabTop-tabHeight*.5f,width*Mathf.Clamp01(_monsterTabWidthFraction),tabHeight);
            float bodyTop=Mathf.Max(25f,tabTop-tabHeight-16f),bodyHeight=Mathf.Max(1f,bodyTop-24f);
            PortraitResponsiveLayout.Place((RectTransform)_detailScroll.transform,width*.5f,(bodyTop+24f)*.5f,inner,bodyHeight);
            PortraitResponsiveLayout.Place(_monsterGrowth,width*.5f,(bodyTop+24f)*.5f,inner,bodyHeight);
            Rect clearance = Rect.MinMaxRect(12f, heroBottom, width - 12f, identityTop - identityHeight - 12f);
            if (portrait != null)
                MonsterSilhouetteLayout.FitHero(_monsterArt, portrait, body, _detailArtGround,
                    _detailArtMaximum, clearance, MonsterSizeContext.Detail);
            if(_detailScroll==null||_detailScroll.content==null)return;
            var content=_detailScroll.content;Canvas.ForceUpdateCanvases();float rowWidth=content.rect.width;
            if(rowWidth<=1)rowWidth=inner-26f;
            float top=12f;
            if(_entry==null||!_entry.CanInspect)DetailFieldNotes(rowWidth,ref top);
            else if(_monsterTab==0)
            {
                if (_detailActions != null && _detailActions.gameObject.activeSelf)
                {
                    float actionsHeight = _partyNotice != null && _partyNotice.gameObject.activeSelf ? 150f : 104f;
                    PlaceTop(_detailActions, rowWidth * .5f, top, rowWidth, actionsHeight);
                    top += actionsHeight + 12f;
                }
                DetailAuthoredText(_formLabel,rowWidth,ref top);
                int count=0;foreach(var form in _forms)if(form!=null&&form.gameObject.activeSelf)count++;
                float gap=10f,formWidth=(rowWidth-gap*Mathf.Max(0,count-1))/Mathf.Max(1,count);int column=0;
                // Stage cards carry the evolution story, so they grow with the free body instead of sitting small above empty space.
                float formHeight=Mathf.Clamp(Mathf.Min(bodyHeight*.6f,formWidth*1.4f),280f,460f);const float labelHeight=84f;
                for(int i=0;i<_forms.Length;i++)if(_forms[i]!=null&&_forms[i].gameObject.activeSelf)
                {
                    PlaceTop((RectTransform)_forms[i].transform,formWidth*.5f+column++*(formWidth+gap),top,formWidth,formHeight);
                    if(i<_monsterFormArt.Length&&_monsterFormArt[i]!=null&&_monsterFormArt[i].sprite!=null)
                    {
                        var sprite=_monsterFormArt[i].sprite;Rect visible=_bounds.TryGetValue(sprite,out Rect b)?b:new Rect(0,0,1,1);
                        // Stage thumbnails are a Codex preview, not a tiny battle HUD
                        // icon: reserve nearly all space above the stage label.
                        MonsterSilhouetteLayout.FitTinted(_monsterFormArt[i],sprite,visible,
                            new Vector2(formWidth*.5f,labelHeight+4f),
                            new Vector2(formWidth*.91f,formHeight-labelHeight-16f),
                            _monsterFormArt[i].color,MonsterSizeContext.Card);
                    }
                }
                if(count>0)top+=formHeight+16f;
                DetailFamilyStory(rowWidth,ref top);
                DetailAuthoredText(_stats,rowWidth,ref top);
                if(_statsGrid!=null&&_statsGrid.gameObject.activeSelf)
                {float gridHeight=Mathf.Max(_monsterStatsGridHeight,Mathf.Min(bodyHeight*.18f,220f));PlaceTop(_statsGrid,rowWidth*.5f,top,rowWidth,gridHeight);top+=gridHeight+24;}
                DetailOverviewNotes(rowWidth,ref top);
            }
            if(_entry!=null&&_entry.CanInspect&&_monsterTab==1)
            {
                DetailAuthoredText(_equippedLabel,rowWidth,ref top);
                DetailAuthoredText(_monsterSkillItemCount,rowWidth,ref top);
                DetailAuthoredText(_monsterSkillNotice,rowWidth,ref top);
                DetailStatEffect(_noticePassiveEffect, rowWidth, ref top);
                DetailStatEffect(_noticeConditionEffect, rowWidth, ref top);
                if(_entry.Owned&&_equippedRoot!=null)
                {
                    int columns=rowWidth>=760?2:1;float cardWidth=(rowWidth-12*(columns-1))/columns;
                    int rows=Mathf.CeilToInt(_equippedPanels.Length/(float)columns);float rowTop=0;
                    for(int row=0;row<rows;row++)
                    {
                        float rowHeight=0;
                        for(int col=0;col<columns;col++){int i=row*columns+col;if(i<_equippedPanels.Length&&_equippedPanels[i]!=null)rowHeight=Mathf.Max(rowHeight,_equippedPanels[i].LayoutArchive(cardWidth,true));}
                        for(int col=0;col<columns;col++){int i=row*columns+col;if(i<_equippedPanels.Length&&_equippedPanels[i]!=null)PlaceTop((RectTransform)_equippedPanels[i].transform,cardWidth*.5f+col*(cardWidth+12),rowTop,cardWidth,rowHeight);}
                        rowTop+=rowHeight+12;
                    }
                    float total=Mathf.Max(0,rowTop-12);PlaceTop(_equippedRoot,rowWidth*.5f,top,rowWidth,total);top+=total+16;
                }
                DetailAuthoredText(_skillLibraryLabel,rowWidth,ref top);
                foreach(var panel in SkillPanels)if(panel!=null&&panel.gameObject.activeSelf)
                {float cardHeight=panel.LayoutArchive(rowWidth,true,true);PlaceTop((RectTransform)panel.transform,rowWidth*.5f,top,rowWidth,cardHeight);top+=cardHeight+14;}
            }
            SetContentSize(content,top+24);
            if(_detailScroll.verticalScrollbar!=null)_detailScroll.verticalScrollbar.gameObject.SetActive(top+24>_detailScroll.viewport.rect.height+1);
        }
        private void DetailFamilyStory(float width,ref float top)
        {
            if(_familyStoryPanel==null||_familyStory==null||!_familyStoryPanel.gameObject.activeSelf)return;
            PlaceTop(_familyStoryPanel,width*.5f,top,width,200f);
            Canvas.ForceUpdateCanvases();
            // The authored story body occupies the lower half of the panel.
            float height=Mathf.Max(200f,(_familyStory.preferredHeight+8f)*2f);
            PlaceTop(_familyStoryPanel,width*.5f,top,width,height);
            top+=height+20f;
        }
        private void DetailOverviewNotes(float width,ref float top)
        {
            if(_monsterHabitatPanel==null||!_monsterHabitatPanel.gameObject.activeSelf||_monsterFieldNotesPanel==null||_detailBody==null)
            {DetailFieldNotes(width,ref top);return;}
            const float gap=16f;
            float columnWidth=(width-gap)*.5f,inset=Mathf.Max(0f,_monsterFieldNotesPadding),notesX=columnWidth+gap+columnWidth*.5f;
            PlaceTop(_detailBody.rectTransform,notesX,top+inset,Mathf.Max(1f,columnWidth-inset*2f),48f);
            float textHeight=Mathf.Max(_detailBody.fontSize*1.35f,_detailBody.preferredHeight+8f);
            PlaceTop(_monsterHabitatPanel,columnWidth*.5f,top,columnWidth,260f);
            Canvas.ForceUpdateCanvases();
            float habitatHeight=_monsterHabitat!=null?(_monsterHabitat.preferredHeight+8f)*4f:0f;
            float height=Mathf.Max(260f,textHeight+inset*2f,habitatHeight);
            PlaceTop(_monsterHabitatPanel,columnWidth*.5f,top,columnWidth,height);
            PlaceTop(_monsterFieldNotesPanel,notesX,top,columnWidth,height);
            PlaceTop(_detailBody.rectTransform,notesX,top+inset,Mathf.Max(1f,columnWidth-inset*2f),textHeight);
            top+=height+16f;
        }
        private void DetailFieldNotes(float width,ref float top)
        {
            if(_detailBody==null||!_detailBody.gameObject.activeSelf)return;
            if(_monsterFieldNotesPanel==null){DetailAuthoredText(_detailBody,width,ref top);return;}
            float inset=Mathf.Max(0f,_monsterFieldNotesPadding);
            float textWidth=Mathf.Max(1f,width-inset*2f);
            PlaceTop(_detailBody.rectTransform,width*.5f,top+inset,textWidth,48);
            float textHeight=Mathf.Max(_detailBody.fontSize*1.35f,_detailBody.preferredHeight+8);
            PlaceTop(_monsterFieldNotesPanel,width*.5f,top,width,textHeight+inset*2f);
            PlaceTop(_detailBody.rectTransform,width*.5f,top+inset,textWidth,textHeight);
            top+=textHeight+inset*2f+12f;
        }
        private static void DetailStatEffect(SkillStatIcon effect, float width, ref float top)
        {
            if (effect == null || !effect.gameObject.activeSelf) return;
            PlaceTop((RectTransform)effect.transform, width * .5f, top, width, 36);
            top += 42;
        }

        private static void DetailAuthoredText(Text text,float width,ref float top)
        {
            if(text==null||!text.gameObject.activeSelf)return;
            PlaceTop(text.rectTransform,width*.5f,top,width,48);
            float height=Mathf.Max(text.fontSize*1.35f,text.preferredHeight+8);
            PlaceTop(text.rectTransform,width*.5f,top,width,height);top+=height+12;
        }
        private static void DetailText(Text text,RectTransform parent,float width,ref float top,int size,TextAnchor alignment)
        {
            if(text==null||!text.gameObject.activeSelf)return;
            text.fontSize=size;text.resizeTextForBestFit=false;text.alignment=alignment;
            PlaceTop(text.rectTransform,width*.5f,top,width,48);
            float height=Mathf.Max(size*1.35f,text.preferredHeight+8);
            PlaceTop(text.rectTransform,width*.5f,top,width,height);top+=height+12;
        }
        private static void SetContentSize(RectTransform rect,float height)
        {rect.anchorMin=new Vector2(0,1);rect.anchorMax=Vector2.one;rect.pivot=new Vector2(.5f,1);rect.sizeDelta=new Vector2(0,height);}
        private static void PlaceTop(RectTransform rect,float x,float top,float width,float height)
        {if(rect==null)return;rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(.5f,1);rect.anchoredPosition=new Vector2(x,-top);rect.sizeDelta=new Vector2(width,height);}
        private static void CodexPlace(RectTransform parent, string name, float x, float y, float width, float height) =>
            PortraitResponsiveLayout.Place(parent.Find(name) as RectTransform, x, y, width, height);
        private void LateUpdate()
        {
            if(!IsOpen)return;
            RefreshPartyRecovery();
            if (_commerceHost == null) _commerceHost = GetComponentInParent<CommerceHost>();
            if (_commerceHost != null && _commerceHost.CoversInput) return;
            if (_layoutCanvas == null) _layoutCanvas = GetComponentInParent<Canvas>();
            PortraitResponsiveLayout.GetDisplayBounds(_layoutCanvas, out Vector2 display, out Rect safe);
            if(((RectTransform)transform).rect.size!=_lastSize||safe!=_lastSafe||display!=_lastDisplay)ApplyLayout();
            if(IsDetailOpen&&_monsterArt!=null&&_monsterArt.enabled)
                _monsterArt.rectTransform.localScale=Vector3.one*MonsterIdleMotion.SampleScale(Time.unscaledTime,1.6f/(2f*Mathf.PI),.009f,0f,AevarethUiPreferences.ReducedMotion).y;
            bool popup=(_element as CodexDropdown)?.IsOpen==true||(_discovery as CodexDropdown)?.IsOpen==true;
            if(popup||_popupWasOpen){_popupWasOpen=popup;return;}
            if(EventSystem.current==null)return;
            var input=EventSystem.current.currentInputModule as InputSystemUIInputModule;
            if(input?.cancel?.action!=null&&input.cancel.action.WasPerformedThisFrame()){Cancel();return;}
            GameObject focus=EventSystem.current.currentSelectedGameObject;
            if (SkillLearningOpen) { _skillLearningConfirmation.KeepFocus(focus); return; }
            if (PartyExchangeOpen)
            {
                if (focus==null||!focus.activeInHierarchy||!focus.transform.IsChildOf(_exchangeRoot.transform)) Select(_exchangeCancel);
                return;
            }
            if(_removeConfirmRoot!=null&&_removeConfirmRoot.activeInHierarchy)
            {
                if(focus==null||!focus.activeInHierarchy||!focus.transform.IsChildOf(_removeConfirmRoot.transform))Select(_removeCancelButton);
                return;
            }
            Transform page=IsDetailOpen?_detail.transform:_library.transform;
            if(focus==null||!focus.activeInHierarchy||!focus.transform.IsChildOf(page))
            {if(IsDetailOpen)Select(_detailBack);else FocusFirst();focus=EventSystem.current.currentSelectedGameObject;}
            if(focus!=_lastFocus)
            {
                _lastFocus=focus;
                if(focus!=null&&!CommerceUi.PointerIsPressed())RevealFocus(IsDetailOpen?_detailScroll:_monsterScroll,focus.transform as RectTransform);
            }
        }
        private void ConfigureNavigation()
        {
            if (SkillLearningOpen) return;
            GameObject page=PartyExchangeOpen?_exchangeRoot:_removeConfirmRoot!=null&&_removeConfirmRoot.activeInHierarchy?_removeConfirmRoot:IsDetailOpen?_detail:_library;if(page==null)return;
            var controls=new List<Selectable>();
            foreach(var control in page.GetComponentsInChildren<Selectable>())if(control.IsInteractable())controls.Add(control);
            for(int i=0;i<controls.Count;i++)
            {
                var nav=new Navigation{mode=Navigation.Mode.Explicit};
                nav.selectOnUp=nav.selectOnLeft=controls[(i+controls.Count-1)%controls.Count];
                nav.selectOnDown=nav.selectOnRight=controls[(i+1)%controls.Count];
                controls[i].navigation=nav;
            }
        }
        private static void RevealFocus(ScrollRect scroll,RectTransform rect)
        {
            if(scroll==null||scroll.content==null||scroll.viewport==null||rect==null||!rect.IsChildOf(scroll.content))return;
            Canvas.ForceUpdateCanvases();
            Bounds bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,rect);
            Rect viewport=scroll.viewport.rect;float offset=scroll.content.anchoredPosition.y;
            if(bounds.max.y>viewport.yMax)offset-=bounds.max.y-viewport.yMax;
            else if(bounds.min.y<viewport.yMin)offset+=viewport.yMin-bounds.min.y;
            scroll.StopMovement();scroll.content.anchoredPosition=new Vector2(scroll.content.anchoredPosition.x,Mathf.Clamp(offset,0,Mathf.Max(0,scroll.content.rect.height-viewport.height)));
        }
        private void Cancel()
        {
            if(_cancelFrame==Time.frameCount)return;_cancelFrame=Time.frameCount;
            if (SkillLearningOpen) { _skillLearningConfirmation.Cancel(); return; }
            if (PartyExchangeOpen) { CancelPartyExchange(); return; }
            if(_removeConfirmRoot!=null&&_removeConfirmRoot.activeInHierarchy){CancelCollectionRemoval();return;}
            if (_pendingMonsterSkill != null) { ResetSkillLearning(); RefreshDetail(); return; }
            if(_search.isFocused){_search.DeactivateInputField();FocusFirst();return;}
            if(IsDetailOpen)BackToLibrary();else if(_filtersOpen)SetFiltersOpen(false);else DismissCodex();
        }
        public void OnCancel(BaseEventData eventData){Cancel();eventData.Use();}
        private void FocusFirst()
        {
            if(_ownedLibrary&&_partySlots.Length>0&&_partySlots[0].Entry!=null){Select(_partySlots[0].Inspect);return;}
            if(_results.Count>0&&_cards.Length>0)Select(_cards[0].Button);
            else if(_libraryTab!=LibraryTab.Wild&&_allMonstersTab!=null)Select(_allMonstersTab);
            else if(_ownedMonstersTab!=null)Select(_ownedMonstersTab);
            else Select(_clear);
        }
        private static void Select(Selectable control)
        {if(control!=null&&control.isActiveAndEnabled&&EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(control.gameObject);}
    }
}
