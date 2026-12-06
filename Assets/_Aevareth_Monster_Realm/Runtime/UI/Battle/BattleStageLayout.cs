using System;
using System.Collections.Generic;
using Aevareth.Adventure;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.UI
{
    /// <summary>Places visible monster silhouettes on the painted arena's ground plane.</summary>
    public sealed class BattleStageLayout : MonoBehaviour
    {
        private const float DeckFraction = .25f;
        private const float ReferenceDeckHeight = PortraitResponsiveLayout.ReferenceHeight * DeckFraction;

        [SerializeField] private Image _stageBackground;
        [SerializeField] private BattleEnvironmentMotion _environmentMotion;
        [SerializeField] private Image _enemyArt;
        [SerializeField] private Image _playerArt;
        [SerializeField] private BattleMonsterVisual _enemyVisual;
        [SerializeField] private BattleMonsterVisual _playerVisual;
        [SerializeField] private RectTransform _enemyShadow;
        [SerializeField] private RectTransform _playerShadow;
        [SerializeField] private BattleShadowGraphic _enemySharedShadow, _playerSharedShadow;
        [SerializeField] private RectTransform _enemyHalo;
        [SerializeField] private RectTransform _playerHalo;
        [SerializeField] private Sprite[] _sprites = Array.Empty<Sprite>();
        [SerializeField] private Rect[] _visibleRects = Array.Empty<Rect>();
        // Runtime lookup only; keep the serialized sprite arrays as the authored source of truth.
        private Dictionary<Sprite, Rect> _visibleRectLookup;
        private Rect? _referenceFighterBounds;

        // Ground points are in the same 1080 x 1920 portrait space as the arena art.
        [SerializeField] private Vector2 _grassEnemyGround = new Vector2(805f, 1205f);
        [SerializeField] private Vector2 _waterEnemyGround = new Vector2(835f, 1350f);
        [SerializeField] private Vector2 _fireEnemyGround = new Vector2(805f, 1245f);
        [SerializeField] private Vector2 _playerGround = new Vector2(315f, 835f);
        [SerializeField] private Vector2 _elementalEnemyGround = new Vector2(832f, 1210f);
        [SerializeField] private Vector2 _elementalPlayerGround = new Vector2(313f, 768f);
        [SerializeField] private Vector2 _nearCompanionSize = new Vector2(480f, 455f);
        [SerializeField] private Vector2 _farCompanionSize = new Vector2(350f, 285f);
        [SerializeField] private Vector2 _waterFarCompanionSize = new Vector2(320f, 255f);
        [SerializeField] private MonsterStageSizing _monsterSizing;
        [Header("Combatant size balance")]
        [Tooltip("Scales the wild/trainer monster's fitted battle silhouette relative to its normal size.")]
        [SerializeField, Range(.5f, 2f)] private float _enemySizeMultiplier = 1.3f;
        [Tooltip("Scales the player's own monster's fitted battle silhouette relative to its normal size.")]
        [SerializeField, Range(.5f, 2f)] private float _playerSizeMultiplier = .9f;
        [Header("Authored battlefield composition")]
        [SerializeField] private bool _referenceComposition;
        [Tooltip("Original battlefield contacts used to calibrate monster sizes. Painted placement is authored separately below.")]
        [SerializeField] private Vector2 _referencePlayerContact = new Vector2(.285f, .19f);
        [SerializeField] private Vector2 _referenceEnemyContact = new Vector2(.80f, .41f);
        [SerializeField, Min(0f)] private float _referenceGroundClearance = 44f;
        [Tooltip("Reference slot used to calibrate the unscaled Stage 1 silhouette.")]
        [SerializeField, Min(1f)] private float _referenceMonsterExtent = 440f;
        [Tooltip("Target magnification before the current matchup is fitted inside the battle world.")]
        [SerializeField, Min(1f)] private float _referenceMonsterMagnification = 3f;
        [Tooltip("Fraction of the fitted silhouette used as the Stage 1 size.")]
        [SerializeField, Range(.1f, 1f)] private float _referenceStageOneScale = .80f;
        [Tooltip("Stage 2 silhouette size relative to Stage 1.")]
        [SerializeField, Min(1f)] private float _referenceStageTwoScale = 1.3f;
        [Tooltip("Stage 3 reference size relative to Stage 1, before accounting for the painted body.")]
        [SerializeField, Min(1f)] private float _referenceStageThreeScale = 1.5f;
        [Tooltip("Uniform scale applied to the fitted Stage 3 fighter about its ground contact.")]
        [SerializeField, Range(.1f, 1.5f)] private float _finalFormDisplayScale = .92f;
        [Tooltip("Horizontal space between final-form bodies for a direct attack, in arena units.")]
        [SerializeField, Min(16f)] private float _finalFormApproachGap = 80f;
        [SerializeField] private Vector2 _referenceShadowScale = new Vector2(1.15f, 1f);
        [SerializeField, Min(0f)] private float _referenceShadowOpacity = 1.35f;
        [SerializeField] private Vector2 _referencePlayerShadowOffset = new Vector2(-.02f, -.015f);
        [SerializeField] private Vector2 _referenceEnemyShadowOffset = new Vector2(.01f, -.015f);
        [Header("Direct strike depth")]
        [Tooltip("Relative visual size at the far contact, used by resting poses and direct strikes.")]
        [SerializeField, Range(.6f, .95f)] private float _directStrikeFarScale = DefaultDirectStrikeFarScale;
        public const float DefaultDirectStrikeFarScale = .72f;
        public float DirectStrikeFarScale => Mathf.Clamp(_directStrikeFarScale, .6f, .95f);
        internal bool UsesBattleDeck => _referenceComposition;
        internal bool HasGroundPerspective => _referenceComposition && EnemyGround.y > PlayerGround.y + .001f;
        public float PerspectiveScaleAt(float groundY) => Mathf.Lerp(1f, DirectStrikeFarScale,
            Mathf.InverseLerp(PlayerGround.y, EnemyGround.y, groundY));
        [Serializable]
        private struct ElementGroundAnchor
        {
            public MapElement Element;
            public Vector2 Player;
            public Vector2 Enemy;
            public bool PaintingContacts;
        }
        [Tooltip("Per-element ground contacts in 1080 x 1920 coordinates. Painting Contacts projects them through the source painting's cover crop without changing monster sizes.")]
        [SerializeField] private ElementGroundAnchor[] _elementGroundAnchors = Array.Empty<ElementGroundAnchor>();
        [Header("Compact health layout (1080 reference)")]
        [SerializeField] private MonsterHealthPanel _enemyHealthPanel, _playerHealthPanel;
        [SerializeField, Min(1f)] private float _healthPanelWidth = 720f, _healthPanelReferenceWidth = 777f, _healthPanelAspect = 777f / 156f;
        [SerializeField, Min(0f)] private float _enemyHealthLeadingInset = 36f, _enemyHealthTopInset = 64f;
        [SerializeField] private float _nameOffset=35f, _nameWidth=500f;
        [SerializeField] private float _healthBarOffset=-45f, _healthBarWidth=440f;
        [SerializeField] private float _healthCountOffset=252f, _healthCountWidth=120f;
        [Header("Lower battle layout (1080 reference)")]
        [Tooltip("Gap between the player health card and the top of the command deck.")]
        [SerializeField, Min(0f)] private float _playerHealthDeckGap = 16f;
        [Tooltip("Player health plate center in the legacy layout.")]
        [SerializeField] private float _playerHealthY = 505f;
        [SerializeField] private float _playerHealthCenterOffset=-80f, _playerNameY=530f, _playerBarY=480f;
        [SerializeField, Min(1f)] private float _playerHealthWidth = 560f;
        [SerializeField] private float _actionY=505f, _actionDiameter=120f;
        [SerializeField] private float _itemOffset=-450f, _retreatOffset=310f, _switchOffset=450f;
        [SerializeField] private float _skillGridY=212f, _skillCardHeight=190f;
        private MapDefinition _map;
        private Sprite _enemySprite, _playerSprite;
        private int _enemyStage, _playerStage;
        private Rect _enemyFrameBody, _playerFrameBody;
        private struct DirectBody
        {
            public Sprite Sprite;
            public Rect Bounds;
        }
        private DirectBody _enemyDirectBody, _playerDirectBody;
        private MonsterBattlePresentation _enemyPresentation, _playerPresentation;
        private Vector2 _lastLayoutSize;
        private Rect _lastDisplayBounds;
        private bool _configured;
        public Vector2 EnemyGround { get; private set; }
        public Vector2 PlayerGround { get; private set; }

        /// <summary>Baked at authoring time; textures do not need runtime read access.</summary>
        public void ConfigureSpriteBounds(Sprite[] sprites, Rect[] visibleRects)
        {
            if (sprites == null || visibleRects == null || sprites.Length != visibleRects.Length)
                throw new ArgumentException("Every battle sprite needs its visible bounds.");
            _sprites = (Sprite[])sprites.Clone();
            _visibleRects = (Rect[])visibleRects.Clone();
            _visibleRectLookup = null;
            _referenceFighterBounds = null;
        }

        public void Configure(MapDefinition map, MonsterDefinition enemy, MonsterDefinition player, int enemyLevel = 1, int playerLevel = 1,
            int enemyStage = 0, int playerStage = 0)
        {
            _map = map;
            enemyStage = enemy != null ? enemy.ResolveEvolutionStage(enemyLevel, enemyStage) : 1;
            playerStage = player != null ? player.ResolveCompanionEvolutionStage(playerLevel, playerStage) : 1;
            _enemyStage = enemyStage;
            _playerStage = playerStage;
            _enemySprite = enemy != null ? enemy.GetCanonicalForStage(enemyStage) : null;
            _playerSprite = player != null ? (_playerVisual != null && _playerVisual.Renderer != null
                ? player.GetCanonicalForStage(playerStage) : player.GetBackForStage(playerStage)) : null;
            _enemyPresentation = enemy != null ? enemy.GetBattlePresentationForStage(enemyStage) : MonsterBattlePresentation.Grounded;
            _playerPresentation = player != null ? player.GetBattlePresentationForStage(playerStage) : MonsterBattlePresentation.Grounded;
            if (_enemyVisual != null) _enemyVisual.SetFacing(enemy != null && enemy.ShouldFlipForStage(enemyStage, false));
            if (_playerVisual != null) _playerVisual.SetFacing(player != null && player.ShouldFlipForStage(playerStage, true));
            _configured = true;
            _lastLayoutSize = Vector2.zero;
            ApplyResponsiveLayout();
        }

        /// <summary>Called only between battle animations, so a resize never resets an active strike.</summary>
        public void RefreshItemDrawerLayout() { _lastLayoutSize=Vector2.zero; ApplyResponsiveLayout(); }

        public void ApplyResponsiveLayout()
        {
            RectTransform arena = _stageBackground != null ? _stageBackground.transform.parent as RectTransform : null;
            RectTransform content = arena != null ? arena.parent as RectTransform : null;
            if (content == null || content.rect.width <= 0f || content.rect.height <= 0f) return;
            Vector2 size = content.rect.size;
            Rect displayBounds = DisplayBounds(arena, size);
            if (size == _lastLayoutSize && displayBounds == _lastDisplayBounds) return;
            LayoutControls(content, size);
            if (_referenceComposition) _environmentMotion?.FitViewport(content, DeckHeight(size.y));
            GetComponent<GildedBattleView>()?.ApplyHealthPlates();
            if (!_configured) return;
            MapDefinition map = _map;
            MapElement element = map != null ? map.Element : MapElement.Grass;
            _environmentMotion?.BindWorld(map);
            Color tint = _environmentMotion != null ? _environmentMotion.FighterTint : Color.white;
            _playerVisual?.SetArenaTint(tint);
            _enemyVisual?.SetArenaTint(tint);
            if (_stageBackground != null)
            {
                _stageBackground.sprite = map != null ? map.BattleArt : null;
                _stageBackground.enabled = false;
                _stageBackground.preserveAspect = false;
                _stageBackground.raycastTarget = false;
            }
            bool originalArena = element == MapElement.Grass || element == MapElement.Water;
            Vector2 enemyGround = element == MapElement.Water ? _waterEnemyGround
                : originalArena ? _grassEnemyGround : _elementalEnemyGround;
            Vector2 playerGround = originalArena ? _playerGround : PaintedGround(element,false,map != null ? map.BattleArt : null);
            if(!originalArena) enemyGround=PaintedGround(element,true,map != null ? map.BattleArt : null);
            bool hasAnchors = TryGroundAnchors(element, out Vector2 authoredPlayer, out Vector2 authoredEnemy);
            bool paintingContacts = hasAnchors && Array.Exists(_elementGroundAnchors, anchor => anchor.Element == element && anchor.PaintingContacts);
            if (hasAnchors)
            {
                playerGround = authoredPlayer;
                enemyGround = authoredEnemy;
            }
            if (_referenceComposition)
            {
                float deckHeight = DeckHeight(size.y);
                float scale = ReferenceScale(size);
                Vector2 field = new Vector2(1080f, (size.y - deckHeight) / scale);
                playerGround = Vector2.Scale(_referencePlayerContact, field);
                enemyGround = Vector2.Scale(_referenceEnemyContact, field);
                arena.anchorMin = arena.anchorMax = Vector2.zero;
                arena.pivot = new Vector2(.5f, field.y * .5f / 1920f);
                arena.sizeDelta = new Vector2(1080f, 1920f);
                arena.localScale = Vector3.one * scale;
                arena.localRotation = Quaternion.identity;
                arena.anchoredPosition = new Vector2(size.x * .5f, (deckHeight + size.y) * .5f);
            }
            if (!_referenceComposition && paintingContacts && _environmentMotion != null && _environmentMotion.PaintingTransform != null && map?.BattleArt != null)
            {
                // The modern stage floats above a fullscreen painting. Project measured pixels through that actual cover crop.
                playerGround = _environmentMotion.ProjectPaintingContact(authoredPlayer, arena);
                enemyGround = _environmentMotion.ProjectPaintingContact(authoredEnemy, arena);
            }
            if (_referenceComposition)
            {
                Rect band = ArenaCombatantBounds(arena, content, size);
                KeepContactsInView(band, ref playerGround, ref enemyGround);
                PlayerGround = playerGround;
                EnemyGround = enemyGround;
                Rect body = ReferenceFighterBounds();
                float farScale = PerspectiveScaleAt(enemyGround.y);
                float horizontalClearance = (enemyGround.x - playerGround.x - 32f) /
                    (body.xMax - body.xMin * farScale);
                float verticalClearance = (enemyGround.y - playerGround.y - 32f) /
                    (body.yMax - body.yMin * farScale);
                // A diagonal composition can separate the full silhouettes on either axis.
                float room = Mathf.Max(1f, Mathf.Min(ExtentAt(playerGround, band, body),
                    ExtentAt(enemyGround, band, body) / farScale, Mathf.Max(horizontalClearance, verticalClearance)));
                float stageOneWeight = _monsterSizing != null ? _monsterSizing.ForStage(1) / _monsterSizing.MaximumScale : 1f;
                float target = _referenceMonsterExtent * _referenceMonsterMagnification * stageOneWeight;
                float baseline = Mathf.Min(target, room) * _referenceStageOneScale;
                // Reserve room for the largest form so switching monsters cannot resize the other fighter.
                float stageOneExtent = Mathf.Min(baseline, room / Mathf.Max(_referenceStageTwoScale, _referenceStageThreeScale));
                Vector2 stageOneMaximum = Vector2.one * stageOneExtent;
                Fit(_enemyArt, _enemySprite, enemyGround, stageOneMaximum * (farScale * ReferenceEvolutionScale(_enemyStage)),
                    _enemyShadow, _enemyHalo, band);
                Fit(_playerArt, _playerSprite, playerGround, stageOneMaximum * ReferenceEvolutionScale(_playerStage),
                    _playerShadow, _playerHalo, band);
                if (paintingContacts && _environmentMotion != null && _environmentMotion.PaintingTransform != null && map?.BattleArt != null)
                {
                    // Fit at the original calibration contacts first: final-form gains also depend on their spacing.
                    // Only placement follows the new painting, so a world or crop change cannot resize a fighter.
                    playerGround = _environmentMotion.ProjectPaintingContact(authoredPlayer, arena);
                    enemyGround = _environmentMotion.ProjectPaintingContact(authoredEnemy, arena);
                    float halfSlot = stageOneExtent * Mathf.Max(_referenceStageTwoScale, _referenceStageThreeScale) * .5f;
                    // Tall cover crops narrow the landing surfaces. Stay on their flat inner area with a
                    // shared growth envelope, so evolving or switching a monster does not move its feet.
                    playerGround.x = Mathf.Clamp(playerGround.x, band.xMin + halfSlot, band.xMax - halfSlot);
                    enemyGround.x = Mathf.Clamp(enemyGround.x, band.xMin + halfSlot * farScale, band.xMax - halfSlot * farScale);
                    PlaceOnPainting(_playerArt, playerGround, band);
                    PlaceOnPainting(_enemyArt, enemyGround, band);
                }
            }
            else FitLegacyFighters(element, arena, content, size, displayBounds, enemyGround, playerGround);
            PortraitResponsiveLayout.Stretch(_stageBackground.rectTransform);
            _stageBackground.enabled=false;
            EnemyGround = enemyGround;
            PlayerGround = playerGround;
            SyncGrounding();
            if (_environmentMotion != null) _environmentMotion.Configure(map, enemyGround, playerGround);
            _lastLayoutSize = size;
            _lastDisplayBounds = displayBounds;
        }

        private void FitLegacyFighters(MapElement element, RectTransform arena, RectTransform content, Vector2 size,
            Rect displayBounds, Vector2 enemyGround, Vector2 playerGround)
        {
            Vector2 enemySize = element == MapElement.Water ? _waterFarCompanionSize : _farCompanionSize;
            float framingScale = _monsterSizing != null ? _monsterSizing.MaximumScale : 1f;
            Fit(_enemyArt, _enemySprite, enemyGround, enemySize * framingScale * _enemySizeMultiplier,
                _enemyShadow, _enemyHalo);
            Fit(_playerArt, _playerSprite, playerGround, _nearCompanionSize * framingScale * _playerSizeMultiplier, _playerShadow, _playerHalo);
            Vector2 enemyVisible = _enemySprite != null && _enemyArt != null
                ? Vector2.Scale(_enemyArt.rectTransform.sizeDelta, VisibleRect(_enemySprite).size) : enemySize;
            Vector2 playerVisible = _playerSprite != null && _playerArt != null
                ? Vector2.Scale(_playerArt.rectTransform.sizeDelta, VisibleRect(_playerSprite).size) : _nearCompanionSize;
            if (_monsterSizing != null)
            {
                // Reserve the largest form for framing. Refitting to each current form would
                // zoom small monsters up and large ones down, cancelling visible evolution.
                enemyVisible = enemySize * _monsterSizing.MaximumScale;
                playerVisible = _nearCompanionSize * _monsterSizing.MaximumScale;
            }
            Rect enemyReserve = FramingRect(_enemySprite, enemyVisible);
            Rect playerReserve = FramingRect(_playerSprite, playerVisible);
            Vector2 separation = enemyGround + enemyReserve.center - (playerGround + playerReserve.center);
            float distance = separation.magnitude;
            Vector2 strike = separation.normalized * Mathf.Min(distance * .78f, Mathf.Max(0f, distance - 150f));
            bool drawerOpen=content.Find("Battle Items Drawer") is RectTransform drawer && drawer.gameObject.activeSelf;
            if(drawerOpen)strike=Vector2.zero;
            Rect enemyBounds = FighterPresentationBounds(enemyGround, enemyReserve, -strike);
            Rect playerBounds = FighterPresentationBounds(playerGround, playerReserve, strike);
            Rect fighters = Rect.MinMaxRect(Mathf.Min(enemyBounds.xMin, playerBounds.xMin),
                Mathf.Min(enemyBounds.yMin, playerBounds.yMin), Mathf.Max(enemyBounds.xMax, playerBounds.xMax),
                Mathf.Max(enemyBounds.yMax, playerBounds.yMax));
            FitPresentation(arena, content, size, displayBounds, fighters);
        }

        private bool TryGroundAnchors(MapElement element, out Vector2 player, out Vector2 enemy)
        {
            if (_elementGroundAnchors != null)
                foreach (var anchor in _elementGroundAnchors)
                    if (anchor.Element == element && IsArenaPoint(anchor.Player) && IsArenaPoint(anchor.Enemy))
                    {
                        player = anchor.Player;
                        enemy = anchor.Enemy;
                        return true;
                    }
            player = enemy = Vector2.zero;
            return false;
        }

        private static bool IsArenaPoint(Vector2 point) =>
            !float.IsNaN(point.x) && !float.IsInfinity(point.x) && !float.IsNaN(point.y) && !float.IsInfinity(point.y) &&
            point.x >= 0f && point.x <= 1080f && point.y >= 0f && point.y <= 1920f;

        /// <summary>Stores source pixels from the top left in the existing 1080 x 1920 ground-anchor space.</summary>
        public static Vector2 PaintingContact(Vector2 source, Vector2 sourceSize) =>
            new Vector2(source.x / sourceSize.x * 1080f, (1f - source.y / sourceSize.y) * 1920f);

        private Rect CombatantBounds(RectTransform content, Vector2 size)
        {
            float scale = ReferenceScale(size);
            return Rect.MinMaxRect(6f * scale,
                PanelEdge(content, _playerHealthPanel, true, 661f * scale) + 12f * scale,
                size.x - 6f * scale,
                PanelEdge(content, _enemyHealthPanel, false, size.y - 260f * scale) - 12f * scale);
        }

        private Rect ArenaCombatantBounds(RectTransform arena, RectTransform content, Vector2 size)
        {
            Rect band = CombatantBounds(content, size);
            Vector2 min = (Vector2)arena.InverseTransformPoint(content.TransformPoint(content.rect.min + band.min)) - arena.rect.min;
            Vector2 max = (Vector2)arena.InverseTransformPoint(content.TransformPoint(content.rect.min + band.max)) - arena.rect.min;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void KeepContactsInView(Rect band, ref Vector2 player, ref Vector2 enemy)
        {
            if (band.width <= 0f || band.height <= 0f) return;
            float inset = band.width * .13f;
            float left = band.xMin + inset, right = band.xMax - inset;
            float floor = band.yMin + Mathf.Min(_referenceGroundClearance, band.height * .08f);
            float ceiling = band.yMax - band.height * .34f;
            // A crop may put the measured foreground below the HUD. Translate the
            // contact pair together whenever possible to keep the painted separation.
            Vector2 shift = new Vector2(ContactShift(left - player.x, right - enemy.x),
                ContactShift(floor - player.y, ceiling - enemy.y));
            player += shift;
            enemy += shift;
            player = new Vector2(Mathf.Clamp(player.x, left, right), Mathf.Clamp(player.y, floor, ceiling));
            enemy = new Vector2(Mathf.Clamp(enemy.x, left, right), Mathf.Clamp(enemy.y, floor, ceiling));
        }

        private static float ContactShift(float minimum, float maximum) => minimum <= maximum
            ? Mathf.Clamp(0f, minimum, maximum) : (minimum + maximum) * .5f;

        private static float ExtentAt(Vector2 ground, Rect band, Rect body)
        {
            return Mathf.Min((ground.x - band.xMin) / -body.xMin, (band.xMax - ground.x) / body.xMax,
                VerticalExtentAt(ground.y, band, body.yMin, body.yMax));
        }

        private static float VerticalExtentAt(float groundY, Rect band, float bottom, float top)
        {
            float above = top > 0f ? (band.yMax - groundY) / top : float.PositiveInfinity;
            return bottom < 0f ? Mathf.Min(above, (groundY - band.yMin) / -bottom) : above;
        }

        private float ReferenceEvolutionScale(int stage) => stage switch
        {
            2 => _referenceStageTwoScale,
            3 => _referenceStageThreeScale,
            _ => 1f
        };

        private Rect ReferenceFighterBounds()
        {
            if (_referenceFighterBounds.HasValue) return _referenceFighterBounds.Value;
            Rect reserve = new Rect(-.5f, 0f, 1f, 1f);
            if (_monsterSizing == null || _monsterSizing.Forms == null) return reserve;
            foreach (var form in _monsterSizing.Forms)
            {
                if (form.Monster == null || form.Sprite == null || form.Stage < 1 || form.Stage > MonsterGrowth.MaxEvolutionStage) continue;
                Rect visible = VisibleRect(form.Sprite);
                Vector2 pixels = form.Sprite.rect.size, body = Vector2.Scale(pixels, visible.size);
                float extent = Mathf.Max(body.x, body.y);
                if (extent <= 0f) continue;
                Vector2 contact = _monsterSizing.GroundContact(form.Sprite, visible);
                Vector2 min = Vector2.Scale(visible.min - contact, pixels) / extent;
                Vector2 max = Vector2.Scale(visible.max - contact, pixels) / extent;
                float radius = Mathf.Max(Mathf.Abs(min.x), Mathf.Abs(max.x));
                var presentations = form.Monster.BattlePresentation;
                float hover = presentations != null && form.Stage > 0 && form.Stage <= presentations.Length && presentations[form.Stage - 1].IsValid
                    ? presentations[form.Stage - 1].HoverHeight * body.y / extent : 0f;
                reserve = Rect.MinMaxRect(Mathf.Min(reserve.xMin, -radius), Mathf.Min(reserve.yMin, min.y + hover),
                    Mathf.Max(reserve.xMax, radius), Mathf.Max(reserve.yMax, max.y + hover));
            }
            _referenceFighterBounds = reserve;
            return reserve;
        }

        private static Rect DisplayBounds(RectTransform arena, Vector2 size)
        {
            RectTransform content = arena.parent as RectTransform;
            Canvas canvas = arena.GetComponentInParent<Canvas>();
            RectTransform display = canvas != null ? canvas.transform as RectTransform : null;
            Vector2 center = size * .5f;
            Vector2 fullSize = size;
            if (content != null && display != null)
            {
                Vector2 lower = content.InverseTransformPoint(display.TransformPoint(display.rect.min));
                Vector2 upper = content.InverseTransformPoint(display.TransformPoint(display.rect.max));
                fullSize = upper - lower;
                center = (lower + upper) * .5f - content.rect.min;
            }
            return new Rect(center - fullSize * .5f, fullSize);
        }

        private Rect FramingRect(Sprite sprite, Vector2 maximum)
        {
            Rect reserve = new Rect(-maximum.x * .5f, 0f, maximum.x, maximum.y);
            if (_monsterSizing == null || !_monsterSizing.TryGetForm(sprite, out MonsterDefinition family, out _)) return reserve;
            foreach (var form in _monsterSizing.Forms)
            {
                if (form.Monster != family || form.Sprite == null) continue;
                Rect visible = VisibleRect(form.Sprite);
                Vector2 size = _monsterSizing.FitSpriteSize(form.Sprite, visible, maximum, MonsterSizeContext.Battle);
                Vector2 contact = _monsterSizing.GroundContact(form.Sprite, visible);
                Vector2 lower = Vector2.Scale(visible.min - contact, size), upper = Vector2.Scale(visible.max - contact, size);
                reserve = Rect.MinMaxRect(Mathf.Min(reserve.xMin, lower.x), Mathf.Min(reserve.yMin, lower.y),
                    Mathf.Max(reserve.xMax, upper.x), Mathf.Max(reserve.yMax, upper.y));
            }
            return reserve;
        }

        private static Rect FighterPresentationBounds(Vector2 ground, Rect visible, Vector2 strike)
        {
            // Both direct-attack directions, idle breathing, windup, critical recoil and shadows.
            float halfWidth = Mathf.Max(Mathf.Abs(visible.xMin), Mathf.Abs(visible.xMax)) * 1.045f;
            float height = Mathf.Max(0f, visible.yMax) * 1.008f;
            float sin = Mathf.Sin(5.2f * Mathf.Deg2Rad);
            float horizontal = halfWidth + height * sin + 28f;
            float vertical = Mathf.Max(halfWidth * sin, visible.width * .105f) + Mathf.Max(0f, -visible.yMin) * 1.008f;
            Vector2 end = ground + strike;
            return Rect.MinMaxRect(Mathf.Min(ground.x, end.x) - horizontal,
                Mathf.Min(ground.y, end.y) - vertical, Mathf.Max(ground.x, end.x) + horizontal,
                Mathf.Max(ground.y, end.y) + height + halfWidth * sin + 24f);
        }

        private void FitPresentation(RectTransform arena, RectTransform content, Vector2 size,
            Rect displayBounds, Rect fighters)
        {
            float scale = Mathf.Min(size.x / 1080f, size.y / 1760f);
            float padding = 24f;
            var names = new[] { "EnemyName", "Enemy HP Track", "EnemyHp" };
            float headerBottom = size.y, headerTop = 0f;
            if (_enemyHealthPanel != null)
            {
                var rect = (RectTransform)_enemyHealthPanel.transform;
                float halfHeight = rect.rect.height * Mathf.Abs(rect.localScale.y) * .5f;
                headerBottom = Mathf.Min(headerBottom, rect.anchoredPosition.y - halfHeight);
                headerTop = Mathf.Max(headerTop, rect.anchoredPosition.y + halfHeight);
            }
            else foreach (string name in names)
            {
                RectTransform rect = content.Find(name) as RectTransform;
                if (rect == null) continue;
                headerBottom = Mathf.Min(headerBottom, rect.anchoredPosition.y - rect.rect.height * .5f);
                headerTop = Mathf.Max(headerTop, rect.anchoredPosition.y + rect.rect.height * .5f);
            }
            RectTransform playerName = _playerHealthPanel != null ? (RectTransform)_playerHealthPanel.transform : content.Find("PlayerName") as RectTransform;
            float bottom = playerName != null ? playerName.anchoredPosition.y + playerName.rect.height * Mathf.Abs(playerName.localScale.y) * .5f + padding : 661f * scale;
            float lift = Mathf.Max(0f, size.y - 48f * scale - headerTop);
            // The cinematic zooms around the painting's centered pivot, then adds camera shake.
            float angle = .85f * Mathf.Deg2Rad;
            float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
            float halfSpan = Mathf.Max(540f - fighters.xMin, fighters.xMax - 540f);
            float lower = fighters.yMin - 960f, upper = fighters.yMax - 960f;
            float radius = (halfSpan * cos + Mathf.Max(-lower, upper) * sin) * 1.06f;
            Rect envelope = Rect.MinMaxRect(-radius, (lower * cos - halfSpan * sin) * 1.06f,
                radius, (upper * cos + halfSpan * sin) * 1.06f);
            float cover = Mathf.Max(displayBounds.width / 1080f, displayBounds.height / 1920f);
            float ceiling = headerBottom + lift - padding;
            // A cover candidate must satisfy the painting and the complete moving silhouette at once.
            Vector2 min = new Vector2(Mathf.Max(displayBounds.xMax - 540f * cover, padding - envelope.xMin * cover),
                Mathf.Max(displayBounds.yMax - 960f * cover, bottom + padding - envelope.yMin * cover));
            Vector2 max = new Vector2(Mathf.Min(displayBounds.xMin + 540f * cover, size.x - padding - envelope.xMax * cover),
                Mathf.Min(displayBounds.yMin + 960f * cover, ceiling - padding - envelope.yMax * cover));
            float fit = cover;
            Vector2 center;
            if (displayBounds.width <= displayBounds.height && min.x <= max.x && min.y <= max.y)
                center = new Vector2(Mathf.Clamp(displayBounds.center.x, min.x, max.x), Mathf.Clamp(displayBounds.center.y, min.y, max.y));
            else
            {
                // The existing outer painting remains fullscreen. Fit the grounded arena rather
                // than losing a contact offscreen or collapsing a companion to a one-pixel sprite.
                ceiling = headerBottom - padding;
                fit = Mathf.Min((size.x - padding * 2f) / envelope.width,
                    Mathf.Max(1f, ceiling - bottom - padding * 2f) / envelope.height);
                center = new Vector2(size.x * .5f - envelope.center.x * fit,
                    (bottom + ceiling) * .5f - envelope.center.y * fit);
            }
            arena.anchorMin = arena.anchorMax = Vector2.zero;
            arena.pivot = Vector2.one * .5f;
            arena.sizeDelta = new Vector2(1080f, 1920f);
            arena.localScale = Vector3.one * fit;
            arena.anchoredPosition = center;
            float shift = Mathf.Clamp(center.y + envelope.yMax * fit + padding * 2f - headerBottom, 0f, lift);
            if (_enemyHealthPanel != null) ((RectTransform)_enemyHealthPanel.transform).anchoredPosition += Vector2.up * shift;
            else foreach (string name in names)
            {
                RectTransform rect = content.Find(name) as RectTransform;
                if (rect != null) rect.anchoredPosition += Vector2.up * shift;
            }
        }

        /// <summary>Keeps the sampled cinematic pose inside the existing health plates without changing its timing.</summary>
        public void ConstrainCinematicFrame(Image movingActor = null, bool allowSharedCamera = true, Image otherActor = null)
        {
            if (!_referenceComposition || !_configured) return;
            RectTransform arena = _stageBackground != null ? _stageBackground.transform.parent as RectTransform : null;
            RectTransform content = arena != null ? arena.parent as RectTransform : null;
            if (content == null || content.rect.width <= 0f || content.rect.height <= 0f) return;
            Rect allowed = CombatantBounds(content, content.rect.size);
            if (allowed.width <= 0f || allowed.height <= 0f) return;
            if (!allowSharedCamera)
            {
                ConstrainActor(movingActor, content, allowed);
                if (otherActor != movingActor) ConstrainActor(otherActor, content, allowed);
                return;
            }
            if (!TryFighterBounds(content, out Rect bounds)) return;
            if (bounds.xMin >= allowed.xMin && bounds.xMax <= allowed.xMax &&
                bounds.yMin >= allowed.yMin && bounds.yMax <= allowed.yMax) return;

            float fit = Mathf.Min(1f, Mathf.Min(allowed.width / bounds.width, allowed.height / bounds.height));
            if (fit < 1f)
            {
                arena.localScale *= fit;
                if (!TryFighterBounds(content, out bounds)) return;
            }
            arena.anchoredPosition += new Vector2(
                Mathf.Clamp(0f, allowed.xMin - bounds.xMin, allowed.xMax - bounds.xMax),
                Mathf.Clamp(0f, allowed.yMin - bounds.yMin, allowed.yMax - bounds.yMax));
        }

        private void ConstrainActor(Image actor, RectTransform content, Rect allowed)
        {
            if (actor == null || !TryFighterBounds(content, out Rect bounds, actor)) return;
            if (bounds.xMin >= allowed.xMin && bounds.xMax <= allowed.xMax &&
                bounds.yMin >= allowed.yMin && bounds.yMax <= allowed.yMax) return;
            RectTransform rect = actor.rectTransform;
            float fit = Mathf.Min(1f, Mathf.Min(allowed.width / bounds.width, allowed.height / bounds.height));
            if (fit < 1f)
            {
                rect.localScale *= fit;
                if (!TryFighterBounds(content, out bounds, actor)) return;
            }
            Vector2 pan = new Vector2(
                Mathf.Clamp(0f, allowed.xMin - bounds.xMin, allowed.xMax - bounds.xMax),
                Mathf.Clamp(0f, allowed.yMin - bounds.yMin, allowed.yMax - bounds.yMax));
            Vector2 localPan = rect.parent.InverseTransformVector(content.TransformVector(pan));
            rect.anchoredPosition += localPan;
            RectTransform shadow = actor == _playerArt ? _playerShadow : actor == _enemyArt ? _enemyShadow : null;
            RectTransform halo = actor == _playerArt ? _playerHalo : actor == _enemyArt ? _enemyHalo : null;
            // A clipped jump keeps its grounded shadow; only horizontal travel follows the actor correction.
            if (shadow != null)
            {
                shadow.localScale *= fit;
                shadow.anchoredPosition += Vector2.right * localPan.x;
            }
            if (halo != null) halo.anchoredPosition += Vector2.right * localPan.x;
        }

        private bool TryFighterBounds(RectTransform content, out Rect bounds, Image onlyActor = null)
        {
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            if (onlyActor != null) AccumulateFighterBounds(onlyActor, content, ref min, ref max);
            else
            {
                AccumulateFighterBounds(_enemyArt, content, ref min, ref max);
                AccumulateFighterBounds(_playerArt, content, ref min, ref max);
            }
            bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return bounds.width > 0f && bounds.height > 0f;
        }

        private void AccumulateFighterBounds(Image art, RectTransform content, ref Vector2 min, ref Vector2 max)
        {
            if (art == null || art.sprite == null) return;
            Rect visible = VisibleRect(art.sprite);
            Rect frame = art == _enemyArt && art.sprite == _enemySprite ? _enemyFrameBody :
                art == _playerArt && art.sprite == _playerSprite ? _playerFrameBody : visible;
            RectTransform rect = art.rectTransform;
            Matrix4x4 toContent = content.worldToLocalMatrix * rect.localToWorldMatrix;
            for (int corner = 0; corner < 4; corner++)
            {
                bool left = (corner & 1) == 0;
                float y = (corner & 2) == 0 ? visible.yMin : visible.yMax;
                float frameX = left ? frame.xMin : frame.xMax;
                float fullX = left ? visible.xMin : visible.xMax;
                Vector2 projected = Project(frameX, y);
                // A resting wingtip may crop sideways, but its rotated height must still clear the HUD.
                if (frameX != fullX) projected.y = Project(fullX, y).y;
                min = Vector2.Min(min, projected);
                max = Vector2.Max(max, projected);
            }

            Vector2 Project(float x, float y)
            {
                Vector2 local = Rect.NormalizedToPoint(rect.rect, FacingPoint(art, new Vector2(x, y)));
                return (Vector2)toContent.MultiplyPoint3x4(local) - content.rect.min;
            }
        }

        private static float ReferenceScale(Vector2 size) => Mathf.Min(size.x, size.y * 1080f / 1760f) / 1080f;
        private static float DeckHeight(float height) => height * DeckFraction;

        private static float PanelEdge(RectTransform content, MonsterHealthPanel panel, bool top, float fallback)
        {
            if (panel == null) return fallback;
            var rect = (RectTransform)panel.transform;
            float edge = top ? float.NegativeInfinity : float.PositiveInfinity;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 point = new Vector2((corner & 1) == 0 ? rect.rect.xMin : rect.rect.xMax,
                    (corner & 2) == 0 ? rect.rect.yMin : rect.rect.yMax);
                float y = content.InverseTransformPoint(rect.TransformPoint(point)).y - content.rect.yMin;
                edge = top ? Mathf.Max(edge, y) : Mathf.Min(edge, y);
            }
            return edge;
        }

        /// <summary>Projects arena-local presentation points to another UI container without moving the painted contacts.</summary>
        public Vector2 ProjectToParent(Vector2 arenaPoint, RectTransform destinationParent)
        {
            RectTransform arena = _stageBackground != null ? _stageBackground.transform.parent as RectTransform : null;
            if (arena == null || destinationParent == null) return arenaPoint;
            Vector2 local = destinationParent.InverseTransformPoint(arena.TransformPoint(arena.rect.min + arenaPoint));
            return local - destinationParent.rect.min;
        }

        /// <summary>Repositions only the existing identity controls; also used by explicit scene authoring.</summary>
        public void RefreshIdentityLayout()
        {
            RectTransform arena = _stageBackground != null ? _stageBackground.transform.parent as RectTransform : null;
            RectTransform content = arena != null ? arena.parent as RectTransform : null;
            if (content == null || content.rect.width <= 0f || content.rect.height <= 0f) return;
            float scale = Mathf.Min(content.rect.width, content.rect.height * 1080f / 1760f) / 1080f;
            var drawer = content.Find("Battle Items Drawer");
            float itemLift = drawer != null && drawer.gameObject.activeSelf ? 150f * scale : 0f;
            LayoutIdentityControls(content, content.rect.size, scale, itemLift);
            GetComponent<GildedBattleView>()?.ApplyHealthPlates();
        }

#if UNITY_EDITOR
        public void AuthorCommandLayout()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Author battle controls outside Play Mode.");
            if (_stageBackground != null && _stageBackground.transform.parent?.parent is RectTransform content)
                LayoutControls(content, new Vector2(PortraitResponsiveLayout.ReferenceWidth, PortraitResponsiveLayout.ReferenceHeight));
        }

#endif

        private void LayoutIdentityControls(RectTransform root, Vector2 size, float scale, float itemLift)
        {
            float center = size.x * .5f;
            Place(root, "EncounterType", center, size.y - 64f * scale, 750f * scale, 38f * scale);
            if (_enemyHealthPanel != null && _playerHealthPanel != null)
            {
                float referenceWidth = Mathf.Max(1f, _healthPanelReferenceWidth);
                float referenceHeight = referenceWidth / Mathf.Max(1f, _healthPanelAspect);
                float panelScale = _healthPanelWidth * scale / referenceWidth;
                float playerScale = _playerHealthWidth * scale / referenceWidth;
                var enemy = (RectTransform)_enemyHealthPanel.transform;
                var player = (RectTransform)_playerHealthPanel.transform;
                float bandLeft = center - 540f * scale;
                float enemyCenter = _referenceComposition
                    ? bandLeft + (_enemyHealthLeadingInset + _healthPanelWidth * .5f) * scale : center;
                float enemyHeight = referenceHeight * panelScale;
                float enemyY = _referenceComposition
                    ? size.y - _enemyHealthTopInset * scale - enemyHeight * .5f : size.y - 165f * scale;
                float plateCenter = center + _playerHealthCenterOffset * scale;
                float playerY = _referenceComposition
                    ? DeckHeight(size.y) + _playerHealthDeckGap * scale + referenceHeight * playerScale * .5f + itemLift
                    : _playerHealthY * scale + itemLift;
                PortraitResponsiveLayout.Place(enemy, enemyCenter, enemyY, referenceWidth, referenceHeight);
                PortraitResponsiveLayout.Place(player, plateCenter, playerY, referenceWidth, referenceHeight);
                enemy.localScale = Vector3.one * panelScale;
                player.localScale = Vector3.one * playerScale;
                _enemyHealthPanel.ApplyLayout();_playerHealthPanel.ApplyLayout();
                return;
            }
            Place(root, "EnemyName", center + _nameOffset * scale, size.y - 140f * scale, _nameWidth * scale, 60f * scale);
            Place(root, "Enemy HP Track", center + _healthBarOffset * scale, size.y - 191f * scale, _healthBarWidth * scale, 44f * scale);
            Place(root, "EnemyHp", center + _healthCountOffset * scale, size.y - 191f * scale, _healthCountWidth * scale, 40f * scale);
            float playerCenter = center + _playerHealthCenterOffset * scale;
            Place(root, "PlayerName", playerCenter + _nameOffset * scale, _playerNameY * scale + itemLift, _nameWidth * scale, 60f * scale);
            Place(root, "Player HP Track", playerCenter + _healthBarOffset * scale, _playerBarY * scale + itemLift, _healthBarWidth * scale, 44f * scale);
            Place(root, "PlayerHp", playerCenter + _healthCountOffset * scale, _playerBarY * scale + itemLift, _healthCountWidth * scale, 40f * scale);
        }

        private void LayoutControls(RectTransform root, Vector2 size)
        {
            float width = size.x, height = size.y, center = width * .5f;
            float scale = ReferenceScale(size);
            float deckHeight = DeckHeight(height);
            float verticalScale = _referenceComposition ? deckHeight / ReferenceDeckHeight : scale;
            var drawer=root.Find("Battle Items Drawer");
            bool itemsOpen=drawer!=null&&drawer.gameObject.activeSelf;float itemLift=itemsOpen?150f*scale:0;
            foreach(string action in new[]{"BattleItemsButton","BattleSwitchButton","BattleRetreatButton","Battle Skill Panel"}){var control=root.Find(action);if(control!=null)control.gameObject.SetActive(!itemsOpen);}
            LayoutIdentityControls(root, size, scale, itemLift);
            float actionY = _actionY * verticalScale + itemLift;
            float actionDiameter = _actionDiameter * Mathf.Min(scale, verticalScale);
            Place(root, "BattleItemsButton", center + _itemOffset * scale, actionY, actionDiameter, actionDiameter);
            Place(root, "BattleRetreatButton", center + _retreatOffset * scale, actionY, actionDiameter, actionDiameter);
            Place(root, "BattleSwitchButton", center + _switchOffset * scale, actionY, actionDiameter, actionDiameter);
            RectTransform skills = root.Find("Battle Skill Panel") as RectTransform;
            if (skills != null)
            {
                float panelWidth = 984f * scale, columnGap = 18f * scale, rowGap = 18f * verticalScale;
                float cardWidth = (panelWidth - columnGap) * .5f, cardHeight = _skillCardHeight * verticalScale;
                PortraitResponsiveLayout.Place(skills, center, _skillGridY * verticalScale + itemLift, panelWidth, cardHeight * 2f + rowGap);
                for (int i = 0; i < 4; i++)
                {
                    string name = "BattleMoveButton" + i;
                    Place(skills, name, cardWidth * .5f + i % 2 * (cardWidth + columnGap),
                        cardHeight * .5f + (1 - i / 2) * (cardHeight + rowGap), cardWidth, cardHeight);
                }
            }
            // Static battle artwork and source hierarchy are baked by the explicit editor author.
            RectTransform result = root.Find("Battle Result Content") as RectTransform;
            if (result != null)
            {
                PortraitResponsiveLayout.Stretch(result);
                float fit = Mathf.Min((width - 64f) / 1080f, (height - 64f) / 1920f);
                PlaceResult(result, "Battle Progression Backdrop", size, fit, 540f, 960f, 950f, 1650f);
                PlaceResult(result, "Battle Result Card", size, fit, 540f, 960f, 950f, 1650f);
                var capture = result.Find("Battle Capture Result Card") as RectTransform;
                if (capture != null)
                    PlaceResult(result, "Battle Capture Result Card", size, fit, 540f, 960f, capture.sizeDelta.x, capture.sizeDelta.y);
                PlaceResult(result, "Post Battle Progression", size, fit, 540f, 960f, 1080f, 1920f);
            }
        }

        private static void Place(RectTransform parent, string name, float x, float y, float width, float height) =>
            PortraitResponsiveLayout.Place(parent.Find(name) as RectTransform, x, y, width, height);

        private static void PlaceResult(RectTransform parent, string name, Vector2 size, float fit,
            float x, float y, float width, float height)
        {
            RectTransform rect = parent.Find(name) as RectTransform;
            if (rect == null) return;
            Vector2 center = size * .5f + (new Vector2(x, y) - new Vector2(540f, 960f)) * fit;
            PortraitResponsiveLayout.Place(rect, center.x, center.y, width, height);
            rect.localScale = Vector3.one * fit;
        }

        // Coordinates measured on the delivered paintings, in source pixels from their top-left.
        private static Vector2 PaintedGround(MapElement element,bool enemy,Sprite painting)
        {
            Vector2 source;
            switch(element)
            {
                case MapElement.Fire: source=enemy ? new Vector2(764,456) : new Vector2(304,828); break;
                case MapElement.Air: source=enemy ? new Vector2(806,464) : new Vector2(223,873); break;
                case MapElement.Electric: source=enemy ? new Vector2(610,479) : new Vector2(440,822); break;
                case MapElement.Ice: source=enemy ? new Vector2(731,466) : new Vector2(287,769); break;
                case MapElement.Light: source=enemy ? new Vector2(608,395) : new Vector2(352,872); break;
                case MapElement.Dark: source=enemy ? new Vector2(637,420) : new Vector2(274,870); break;
                case MapElement.Poison: source=enemy ? new Vector2(650,384) : new Vector2(323,865); break;
                default: source=enemy ? new Vector2(666,387) : new Vector2(303,748); break;
            }
            Vector2 size=painting != null ? painting.rect.size : new Vector2(941,1672);
            float scale=Mathf.Max(1080/size.x,1920/size.y);
            return (new Vector2(1080,1920)-size*scale)*.5f+new Vector2(source.x,size.y-source.y)*scale;
        }

        private void Fit(Image art, Sprite sprite, Vector2 ground, Vector2 maximum,
            RectTransform shadow, RectTransform halo, Rect? referenceBand = null)
        {
            if (art == null) return;
            art.sprite = sprite;
            art.enabled = sprite != null;
            art.raycastTarget = false;
            if (shadow != null) shadow.gameObject.SetActive(sprite != null);
            if (halo != null) halo.gameObject.SetActive(sprite != null);
            if (sprite == null) return;

            Rect visible = VisibleRect(sprite);
            Vector2 pixels = sprite.rect.size;
            Vector2 silhouette = Vector2.Scale(pixels, visible.size);
            float scale = Mathf.Min(maximum.x / silhouette.x, maximum.y / silhouette.y);
            RectTransform rect = art.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            // Scaling and breathing now pivot at the visible feet, not the padded image center.
            Vector2 contact = _monsterSizing != null ? _monsterSizing.GroundContact(sprite, visible) : new Vector2(visible.center.x, visible.yMin);
            rect.pivot = FacingPoint(art, contact);
            int fittingStage = _referenceComposition ? 1 : MonsterGrowth.MaxEvolutionStage;
            Vector2 fittedSize = _monsterSizing != null
                ? _monsterSizing.FitSpriteSize(sprite, visible, maximum, MonsterSizeContext.Battle, fittingStage)
                : pixels * scale;
            MonsterBattlePresentation presentation = Presentation(art);
            int stage = art == _enemyArt ? _enemyStage : _playerStage;
            Vector2 coreX = default;
            bool finalForm = referenceBand.HasValue && stage == MonsterGrowth.MaxEvolutionStage;
            if (finalForm)
            {
                float farScale = PerspectiveScaleAt(EnemyGround.y);
                float depth = art == _enemyArt ? farScale : 1f;
                Vector2 nearSize = fittedSize / depth;
                MonsterStageSizing.BattleFinalFormMeasure measure = default;
                _monsterSizing?.TryGetBattleFinalFormMeasure(sprite, out measure);
                coreX = measure.OpticalSpan > 0f ? measure.CoreX : new Vector2(visible.xMin, visible.xMax);
                float halfSlot = maximum.x / depth * Mathf.Max(_referenceStageTwoScale, _referenceStageThreeScale)
                    / _referenceStageThreeScale * .5f;
                fittedSize *= FinalFormScale(nearSize, visible, contact, coreX, presentation.HoverHeight,
                    referenceBand.Value, farScale, halfSlot);
            }
            SetDirectBody(art, visible, coreX, finalForm);
            rect.sizeDelta = fittedSize;
            rect.anchoredPosition = ground + Vector2.up * HoverHeight(art, presentation);
            RefreshFrameBody(art, ground, referenceBand);
            rect.localScale = Vector3.one;
            art.preserveAspect = true;
            art.type = Image.Type.Simple;
            art.color = Color.white;

            float width = rect.sizeDelta.x * visible.width;
            Vector2 shadowSize = Visual(art) != null ? presentation.ShadowScale * width : new Vector2(width * .76f, width * .16f);
            if (_referenceComposition) shadowSize = Vector2.Scale(shadowSize, _referenceShadowScale);
            PlaceGround(shadow, ground + ShadowOffset(art), shadowSize);
            BattleShadowGraphic shadowGraphic = art == _playerArt ? _playerSharedShadow : _enemySharedShadow;
            if (shadowGraphic == null && shadow != null) shadowGraphic = shadow.GetComponent<BattleShadowGraphic>();
            if ((Visual(art) != null || _referenceComposition) && shadowGraphic != null)
            {
                Color tint = shadowGraphic.color;
                tint.a = Mathf.Clamp01(presentation.ShadowOpacity * (_referenceComposition ? _referenceShadowOpacity : 1f));
                shadowGraphic.color = tint;
            }
            PlaceGround(halo, ground, new Vector2(width * 0.92f, width * 0.21f));
            Visual(art)?.Synchronize();
        }

        private void PlaceOnPainting(Image art, Vector2 ground, Rect band)
        {
            if (art == null || art.sprite == null) return;
            art.rectTransform.anchoredPosition = ground + Vector2.up * HoverHeight(art, Presentation(art));
            RefreshFrameBody(art, ground, band);
            Visual(art)?.Synchronize();
        }

        private void RefreshFrameBody(Image art, Vector2 ground, Rect? referenceBand)
        {
            Rect visible = VisibleRect(art.sprite);
            Rect frameBody = visible;
            int stage = art == _enemyArt ? _enemyStage : _playerStage;
            if (referenceBand.HasValue && stage == MonsterGrowth.MaxEvolutionStage)
            {
                MonsterStageSizing.BattleFinalFormMeasure measure = default;
                _monsterSizing?.TryGetBattleFinalFormMeasure(art.sprite, out measure);
                Vector2 coreX = measure.OpticalSpan > 0f ? measure.CoreX : new Vector2(visible.xMin, visible.xMax);
                RectTransform rect = art.rectTransform;
                Rect band = referenceBand.Value;
                // Recalculate at the placed contact, preserving the resting tip crop during camera motion.
                float left = rect.pivot.x + (band.xMin - ground.x) / rect.rect.width;
                float right = rect.pivot.x + (band.xMax - ground.x) / rect.rect.width;
                if (Visual(art) != null && Visual(art).FlipX) (left, right) = (1f - right, 1f - left);
                frameBody.xMin = Mathf.Clamp(left, visible.xMin, coreX.x);
                frameBody.xMax = Mathf.Clamp(right, coreX.y, visible.xMax);
            }
            if (art == _enemyArt) _enemyFrameBody = frameBody;
            else _playerFrameBody = frameBody;
        }

        private float FinalFormScale(Vector2 nearSize, Rect visible, Vector2 contact, Vector2 core, float hover,
            Rect band, float farScale, float halfSlot)
        {
            // Use the complete silhouette for framing and the painted body for encounter spacing.
            float radius = nearSize.x * Mathf.Max(contact.x - visible.xMin, visible.xMax - contact.x);
            float coreRadius = nearSize.x * Mathf.Max(contact.x - core.x, core.y - contact.x);
            float lift = nearSize.y * visible.height * hover;
            var body = Rect.MinMaxRect(-radius, (visible.yMin - contact.y) * nearSize.y + lift,
                radius, (visible.yMax - contact.y) * nearSize.y + lift);
            float limit = RoomAt(PlayerGround, EnemyGround);
            if (_environmentMotion != null && _environmentMotion.PaintingTransform != null && _map?.BattleArt != null &&
                TryGroundAnchors(_map.Element, out Vector2 paintedPlayer, out Vector2 paintedEnemy))
            {
                var arena = (RectTransform)_stageBackground.transform.parent;
                paintedPlayer = _environmentMotion.ProjectPaintingContact(paintedPlayer, arena);
                paintedEnemy = _environmentMotion.ProjectPaintingContact(paintedEnemy, arena);
                paintedPlayer.x = Mathf.Clamp(paintedPlayer.x, band.xMin + halfSlot, band.xMax - halfSlot);
                paintedEnemy.x = Mathf.Clamp(paintedEnemy.x, band.xMin + halfSlot * farScale, band.xMax - halfSlot * farScale);
                // Reserve both placements so painting changes and mixed matchups cannot resize the other fighter.
                limit = Mathf.Min(limit, RoomAt(paintedPlayer, paintedEnemy));
            }

            return Mathf.Clamp(limit, .01f, _finalFormDisplayScale);

            float RoomAt(Vector2 player, Vector2 enemy) => Mathf.Min(ExtentAt(player, band, body),
                ExtentAt(enemy, band, body) / farScale,
                (enemy.x - player.x - _finalFormApproachGap) / (coreRadius * (1f + farScale)));
        }

        public Vector2 VisualCenter(Image art) => VisualPoint(art, 0.5f);
        public Vector2 VisualTop(Image art) => VisualPoint(art, 1f);
        public Vector2 CastPoint(Image art) => SkillSocket(art, true);
        public Vector2 HitPoint(Image art) => SkillSocket(art, false);
        public Vector2 GroundPoint(Image art) => art == _enemyArt ? EnemyGround : PlayerGround;

        /// <summary>Fit presentation effects to painted silhouette bounds in the requested local space.</summary>
        internal Rect VisualBoundsIn(Image art, RectTransform space)
        {
            RectTransform socket = art.rectTransform;
            Rect visible = VisibleRect(art.sprite);
            Rect socketBounds = socket.rect;
            Vector2 first = Rect.NormalizedToPoint(socketBounds, FacingPoint(art, visible.min));
            Vector2 last = Rect.NormalizedToPoint(socketBounds, FacingPoint(art, visible.max));
            Matrix4x4 projection = space.worldToLocalMatrix * socket.localToWorldMatrix;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 local = new Vector2((corner & 1) == 0 ? first.x : last.x,
                    (corner & 2) == 0 ? first.y : last.y);
                Vector2 projected = projection.MultiplyPoint3x4(local);
                min = Vector2.Min(min, projected);
                max = Vector2.Max(max, projected);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private Vector2 SkillSocket(Image art, bool casting)
        {
            if (art == null || art.sprite == null || Visual(art) == null) return VisualCenter(art);
            var presentation = Presentation(art);
            var defaults = MonsterBattlePresentation.Grounded;
            Vector2 point = casting ? presentation.CastPoint : presentation.HitPoint;
            // Stock sockets describe a location on the monster. On padded forms the raw texture
            // midpoint can be entirely above its head. An individually placed socket stays in art space.
            if (point.Equals(casting ? defaults.CastPoint : defaults.HitPoint))
                point = Rect.NormalizedToPoint(VisibleRect(art.sprite), point);
            return NormalizedPoint(art, point);
        }

        private BattleMonsterVisual Visual(Image art) => art == _playerArt ? _playerVisual : art == _enemyArt ? _enemyVisual : null;
        private Vector2 FacingPoint(Image art, Vector2 point) => Visual(art) != null ? Visual(art).FacingPoint(point) : point;
        private MonsterBattlePresentation Presentation(Image art)
        {
            MonsterBattlePresentation value = art == _playerArt ? _playerPresentation : _enemyPresentation;
            return value.IsValid ? value : MonsterBattlePresentation.Grounded;
        }
        private float HoverHeight(Image art, MonsterBattlePresentation presentation) =>
            Visual(art) != null && art != null && art.sprite != null ? art.rectTransform.rect.height * VisibleRect(art.sprite).height * presentation.HoverHeight : 0f;

        private void SetDirectBody(Image art, Rect visible, Vector2 coreX, bool finalForm)
        {
            DirectBody body = default;
            if (finalForm)
            {
                body.Sprite = art.sprite;
                body.Bounds = Rect.MinMaxRect(coreX.x, visible.yMin, coreX.y, visible.yMax);
            }
            if (art == _enemyArt) _enemyDirectBody = body;
            else if (art == _playerArt) _playerDirectBody = body;
        }

        private DirectBody DirectBodyFor(Image art, Rect visible)
        {
            DirectBody body = art == _enemyArt ? _enemyDirectBody : art == _playerArt ? _playerDirectBody : default;
            return body.Sprite == art.sprite ? body :
                new DirectBody { Bounds = visible };
        }

        private float LeadingEdge(Image art, Rect body, float direction)
        {
            float edge = float.NegativeInfinity;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 point = new Vector2((corner & 1) == 0 ? body.xMin : body.xMax,
                    (corner & 2) == 0 ? body.yMin : body.yMax);
                edge = Mathf.Max(edge, direction * NormalizedPoint(art, point).x);
            }
            return edge * direction;
        }

        /// <summary>Approach the opposing body with clearance for both fighters at contact.</summary>
        public Vector2 DirectStrikeDisplacement(Image caster, Image target)
        {
            if (caster == null || target == null || caster.sprite == null || target.sprite == null) return Vector2.zero;
            Rect casterVisible = VisibleRect(caster.sprite), targetVisible = VisibleRect(target.sprite);
            DirectBody casterBody = DirectBodyFor(caster, casterVisible), targetBody = DirectBodyFor(target, targetVisible);
            Vector2 separation = NormalizedPoint(target, targetBody.Bounds.center) - NormalizedPoint(caster, casterBody.Bounds.center);
            float horizontal = Mathf.Abs(separation.x);
            if (horizontal < .001f) return Vector2.zero;
            float casterWidth = caster.rectTransform.rect.width * casterBody.Bounds.width * Mathf.Abs(caster.rectTransform.localScale.x);
            float targetWidth = target.rectTransform.rect.width * targetBody.Bounds.width * Mathf.Abs(target.rectTransform.localScale.x);
            float clearance = (casterWidth + targetWidth) * .5f + 16f;
            float fraction = DirectStrikeTravelFraction(horizontal, clearance);
            if (casterBody.Sprite != null || targetBody.Sprite != null)
            {
                float direction = Mathf.Sign(separation.x);
                float front = LeadingEdge(caster, casterBody.Bounds, direction);
                float opposing = LeadingEdge(target, targetBody.Bounds, -direction);
                float room = Mathf.Max(0f, direction * (opposing - front) - 16f);
                float travelCost = horizontal;
                if (caster == _enemyArt && HasGroundPerspective && separation.y < 0f)
                {
                    // The far caster's leading edge advances as its feet enter the foreground.
                    float frontReach = Mathf.Max(0f, direction * (front - caster.rectTransform.anchoredPosition.x));
                    float depthFraction = -separation.y / (EnemyGround.y - PlayerGround.y);
                    travelCost += frontReach * (1f / DirectStrikeFarScale - 1f) * depthFraction;
                }
                fraction = Mathf.Min(fraction, room / travelCost);
            }
            return separation * fraction;
        }

        /// <summary>
        /// Reserve the visible silhouette clearance and a minimum anchor gap.
        /// Already touching actors stay put instead of moving farther into overlap.
        /// </summary>
        public static float DirectStrikeTravelFraction(float horizontal, float clearance)
        {
            if (horizontal <= .001f) return 0f;
            float available = Mathf.Max(0f, horizontal - Mathf.Max(24f, clearance));
            return Mathf.Clamp(available / horizontal, 0f, .95f);
        }

        private Vector2 VisualPoint(Image art, float height)
        {
            if (art == null || art.sprite == null) return Vector2.zero;
            Rect visible = VisibleRect(art.sprite);
            Vector2 point = new Vector2(visible.center.x, Mathf.Lerp(visible.yMin, visible.yMax, height));
            return NormalizedPoint(art, point);
        }

        private Vector2 NormalizedPoint(Image art, Vector2 point)
        {
            if (art == null || art.sprite == null) return Vector2.zero;
            RectTransform rect = art.rectTransform;
            point = FacingPoint(art, point);
            Vector3 offset = rect.localRotation * Vector3.Scale(Vector2.Scale(point - rect.pivot, rect.rect.size), rect.localScale);
            return rect.anchoredPosition + (Vector2)offset;
        }

        /// <summary>Called after each pose change, including interrupted strikes and captures.</summary>
        public void SyncGrounding() => SyncAirborneGrounding(null, 0f, null, 0f);

        public void SyncAirborneGrounding(Image actor, float lift) => SyncAirborneGrounding(actor, lift, null, 0f);

        public void SyncAirborneGrounding(Image actor, float lift, Image other, float otherLift)
        {
            SyncShadow(_enemyArt, _enemyShadow, _enemyHalo);
            SyncShadow(_playerArt, _playerShadow, _playerHalo);
            AdjustAirborneGrounding(actor, lift);
            if (other != actor) AdjustAirborneGrounding(other, otherLift);
            SortCombatants(_enemyArt == actor ? lift : _enemyArt == other ? otherLift : 0f,
                _playerArt == actor ? lift : _playerArt == other ? otherLift : 0f);
        }

        private void AdjustAirborneGrounding(Image actor, float lift)
        {
            if (actor == null || lift == 0f) return;
            RectTransform shadow = actor == _playerArt ? _playerShadow : actor == _enemyArt ? _enemyShadow : null;
            RectTransform halo = actor == _playerArt ? _playerHalo : actor == _enemyArt ? _enemyHalo : null;
            if (shadow != null)
            {
                shadow.anchoredPosition -= Vector2.up * lift;
                shadow.localScale *= Mathf.Lerp(1, .78f, Mathf.Clamp01(lift / 150f));
            }
            if (halo != null) halo.anchoredPosition -= Vector2.up * lift;
        }

        private void SyncShadow(Image art, RectTransform shadow, RectTransform halo)
        {
            if (art == null) return;
            Vector2 point = GroundContact(art);
            Vector3 scale = art.rectTransform.localScale;
            if (shadow != null)
            {
                shadow.anchoredPosition = point + ShadowOffset(art);
                shadow.localScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.x), 1f);
            }
            if (halo != null) halo.anchoredPosition = point;
        }

        private Vector2 GroundContact(Image art) =>
            art.rectTransform.anchoredPosition - Vector2.up * HoverHeight(art, Presentation(art));

        private void SortCombatants(float enemyLift, float playerLift)
        {
            if (!_referenceComposition || _enemyArt == null || _playerArt == null) return;
            SpriteRenderer enemy = _enemyVisual?.Renderer, player = _playerVisual?.Renderer;
            if (enemy == null || player == null) return;
            bool enemyNear = GroundContact(_enemyArt).y - enemyLift < GroundContact(_playerArt).y - playerLift;
            if (enemyNear ? enemy.sortingOrder > player.sortingOrder : player.sortingOrder > enemy.sortingOrder) return;
            int far = Mathf.Min(enemy.sortingOrder, player.sortingOrder);
            enemy.sortingOrder = enemyNear ? far + 1 : far;
            player.sortingOrder = enemyNear ? far : far + 1;
        }

        private Vector2 ShadowOffset(Image art)
        {
            if (!_referenceComposition || art == null || art.sprite == null) return Vector2.zero;
            float width = art.rectTransform.rect.width * VisibleRect(art.sprite).width * Mathf.Abs(art.rectTransform.localScale.x);
            return (art == _playerArt ? _referencePlayerShadowOffset : _referenceEnemyShadowOffset) * width;
        }

        private void EnsureVisibleRectLookup()
        {
            if (_visibleRectLookup != null) return;
            int count = Mathf.Min(_sprites?.Length ?? 0, _visibleRects?.Length ?? 0);
            var lookup = new Dictionary<Sprite, Rect>(count);
            for (int i = 0; i < count; i++)
            {
                Sprite key = _sprites[i];
                Rect rect = _visibleRects[i];
                // The original scan chose the first valid rectangle, not the first entry.
                if (key != null && rect.width > 0f && rect.height > 0f && !lookup.ContainsKey(key))
                    lookup.Add(key, rect);
            }
            _visibleRectLookup = lookup;
        }

        private Rect VisibleRect(Sprite sprite)
        {
            EnsureVisibleRectLookup();
            if (sprite != null && _visibleRectLookup.TryGetValue(sprite, out Rect rect))
                return _monsterSizing != null ? _monsterSizing.VisibleBounds(sprite, rect) : rect;
            // A null sprite can still be present in old authored data; preserve the scan semantics.
            if (sprite == null && _sprites != null && _visibleRects != null)
            {
                int count = Mathf.Min(_sprites.Length, _visibleRects.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_sprites[i] != null) continue;
                    Rect legacy = _visibleRects[i];
                    if (legacy.width > 0f && legacy.height > 0f)
                        return _monsterSizing != null ? _monsterSizing.VisibleBounds(sprite, legacy) : legacy;
                }
            }
            Rect fallback = new Rect(0f, 0f, 1f, 1f);
            return _monsterSizing != null ? _monsterSizing.VisibleBounds(sprite, fallback) : fallback;
        }

        private void OnValidate()
        {
            _visibleRectLookup = null;
            _referenceFighterBounds = null;
        }

        private static void PlaceGround(RectTransform rect, Vector2 point, Vector2 size)
        {
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = point;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
        }
    }
}
