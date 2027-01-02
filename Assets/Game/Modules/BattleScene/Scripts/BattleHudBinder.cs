using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using BattleOutcome = AstralOath.Shared.Battle.BattleOutcome;
using SpineEffect = AstralOath.Client.BattleScene.BattleHudPreview.SpineEffect;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleHudBinder : IDisposable
    {
        // The authored 1280x720 coordinates map to a 1920x1080 Canvas.
        // The legacy HUD Spine exports include a 2.24x attachment scale.
        private const float EffectScale = 1.5f / 2.24f;
        private const float SkillOutlineScale = EffectScale * 0.94f;
        // Skill icons sit 3.5 authoring pixels right and 2.5 below their frames.
        private static readonly Vector3 SkillFrameOffset = new Vector3(-5.25f, 3.75f, 0f);
        private const float BurnSelectionDelay = 0.231f;
        // The preview's acting Ras can Soul Burn S2. Live combat will supply this state.
        private int burnSkillIndex = 1;
        internal BattleSimulationPreview Simulation { get; private set; }

        private readonly BindingScope scope;
        private readonly GameButton startPreview;
        private readonly GameButton pause;
        private readonly GameButton auto;
        private Image autoArrows;
        private float autoDegrees;
        private readonly BattleHud.PauseControls pauseControls;
        private readonly GameButton burn;
        private readonly GameButton[] skills;
        private readonly Image[] selectedArtwork;
        private readonly Image burnImage;
        private readonly Sprite burnNormal;
        private readonly Sprite burnPressed;
        private readonly Sprite cancelNormal;
        private readonly Sprite cancelPressed;
        private readonly ISkeletonPlayer buttonEffect;
        private readonly ISkeletonPlayer selectionEffect;
        private readonly ISkeletonPlayer introEffect;
        private readonly ISkeletonPlayer useEffect;
        private readonly Transform particleAnchor;
        private readonly BattleHudParticles[] normalParticles;
        private readonly BattleHudParticles[] burnParticles;
        private readonly BattleHudParticles useParticles;
        private int selected = -1;
        private bool armed;
        private bool onlineBattle, leaving;
        private DungeonPauseBinder dungeonPause;
        private readonly BindingMap hud;
        private bool returnArtworkApplied;
        private float pendingBurnSelection = -1f;

        internal BattleHudBinder(BindingMap map, Sprite burnPressed, Sprite cancelNormal, Sprite cancelPressed,
            SpineEffect burnButton, SpineEffect selection, SpineEffect intro, SpineEffect soulUse,
            TextAsset[] particleDefinitions, Texture2D[] particleTextures, UnityAction startBattle, Func<string, string> label, GameObject confirmPrefab = null)
        {
            hud=map;
            startPreview = map.Require<GameButton>("startPreview");
            pause = map.Require<GameButton>("pause");
            auto = map.Require<GameButton>("auto");
            burn = map.Require<GameButton>("soulBurn");
            skills = new[] { map.Require<GameButton>("skill1"), map.Require<GameButton>("skill2"), map.Require<GameButton>("skill3") };
            foreach (var skill in skills) skill.KeepBrightnessOnPress = true;
            selectedArtwork = new[] { map.Require<Image>("skillSelected1"), map.Require<Image>("skillSelected2"),
                map.Require<Image>("skillSelected3") };
            burnImage = (Image)burn.targetGraphic;
            burnNormal = burnImage.sprite;
            this.burnPressed = burnPressed;
            this.cancelNormal = cancelNormal;
            this.cancelPressed = cancelPressed;
            scope = new BindingScope(CancellationToken.None);

            try
            {
                pauseControls = BattleHud.CreatePauseControls(map, label, confirmPrefab);
                scope.Add(pauseControls.Dispose);
                pause.interactable = false;
                Bind(pause, PauseBattle);
                var autoGraphic = auto.targetGraphic;
                bool autoRaycast = autoGraphic.raycastTarget;
                bool autoInteractable = auto.interactable;
                Color autoColor = autoGraphic.color;
                autoGraphic.raycastTarget = true;
                auto.interactable = false;
                Bind(auto, () => Simulation?.ToggleAuto());
                scope.Add(() =>
                {
                    if (!auto) return;
                    autoGraphic.raycastTarget = autoRaycast;
                    autoGraphic.color = autoColor;
                    auto.interactable = autoInteractable;
                });
                Bind(pauseControls.Continue, ResumeBattle);
                if (startBattle != null) Bind(pauseControls.Restart, startBattle);
                var burnSkill = skills[burnSkillIndex].transform;
                var canvas = map.GetComponentInParent<Canvas>();
                int aboveHud = canvas.sortingOrder + 1;
                buttonEffect = Create(burnButton, burn.transform, "Burn Button", aboveHud + 1);
                selectionEffect = Create(selection, burnSkill, "Skill Selection", aboveHud + 1, SkillOutlineScale);
                selectionEffect.Root.transform.localPosition = SkillFrameOffset;
                introEffect = Create(intro, burnSkill, "Burn Intro", aboveHud + 3);
                introEffect.Root.transform.localPosition = SkillFrameOffset;
                useEffect = Create(soulUse, burn.transform, "Soul Burn Use", aboveHud + 1);

                var source = particleDefinitions.ToDictionary(item => SourceAssetKey.Of(item), StringComparer.Ordinal);
                var textures = particleTextures.ToDictionary(item => SourceAssetKey.Of(item) + ".sct", StringComparer.Ordinal);
                particleAnchor = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Skill Selection Particles")).transform;
                particleAnchor.SetParent(burnSkill, false);
                particleAnchor.localPosition = SkillFrameOffset;
                scope.Add(() =>
                {
                    if (particleAnchor)
                        UnityEngine.Object.Destroy(particleAnchor.gameObject);
                });
                normalParticles = new[]
                {
                    Particle("hud_icon_select_pati1", particleAnchor, 110, 2),
                    Particle("hud_icon_select_pati2", particleAnchor, -118, 2)
                };
                burnParticles = new[]
                {
                    Particle("soul_burn_loop_pati", particleAnchor, 0, -1),
                    Particle("hud_icon_select_pati3", particleAnchor, 110, 2),
                    Particle("hud_icon_select_pati4", particleAnchor, -118, 2),
                    Particle("soul_burn_pati_01", particleAnchor, 0, 4)
                };
                useParticles = Particle("ui_soul_burn_use_pati", burn.transform, 0, 2);

                scope.Add(() =>
                {
                    if (burn && burnImage)
                    {
                        SetBurnArtwork(false);
                        burnImage.canvasRenderer.SetAlpha(1f);
                    }
                });
                scope.Add(() =>
                {
                    foreach (var artwork in selectedArtwork)
                        if (artwork)
                            artwork.gameObject.SetActive(false);
                    foreach (var skill in skills)
                        if (skill)
                        {
                            skill.interactable = true;
                            skill.targetGraphic.color = Color.white;
                        }
                });
                SetBurnArtwork(false);
                Play(buttonEffect, "burn_intro", false);
                UpdateBurnButtonVisual();
                if (startBattle != null)
                {
                    Bind(startPreview, startBattle);
                    scope.Add(() =>
                    {
                        if (startPreview)
                            startPreview.gameObject.SetActive(false);
                    });
                    startPreview.gameObject.SetActive(true);
                }
                Bind(burn, () =>
                {
                    if (!burn.interactable) return;
                    if (Simulation == null) ToggleBurn();
                    else Simulation.ToggleBurn();
                });
                for (int i = 0; i < skills.Length; i++)
                {
                    int index = i;
                    Bind(skills[i], () =>
                    {
                        if (!skills[index].interactable) return;
                        if (Simulation == null) SelectSkill(index);
                        else Simulation.ChooseSkill(index);
                    });
                }

                BattleHudParticles Particle(string name, Transform anchor, float y, int layer)
                {
                    // Map CFX z=-1 to just above the HUD, behind the other effect layers.
                    var effect = new BattleHudParticles(source[name + ".particle"], textures, anchor,
                        new Vector2(0, y), EffectScale, aboveHud + Mathf.Max(0, layer));
                    scope.Add(effect.Dispose);
                    return effect;
                }
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }

        // delta 是表现帧秒数，返回 void。顶栏箭头按真实时间旋转，切换倍速不加速按钮。
        internal void Tick(float delta)
        {
            if (Simulation?.IsPaused == true) return;
            if (autoArrows && autoArrows.isActiveAndEnabled)
            {
                autoDegrees = Mathf.Repeat(autoDegrees + Mathf.Max(0f, delta) * 180f, 360f);
                autoArrows.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -autoDegrees);
            }
            buttonEffect.Tick(delta);
            if (buttonEffect.CurrentAnimation == "burn_intro" && buttonEffect.Time >= buttonEffect.Duration)
                Play(buttonEffect, "burn_loop", true);
            UpdateBurnButtonVisual();

            TickOneShot(introEffect, delta);
            TickOneShot(useEffect, delta);
            if (selectionEffect.Root.activeSelf)
                selectionEffect.Tick(delta);

            if (pendingBurnSelection >= 0f)
            {
                pendingBurnSelection -= delta;
                if (pendingBurnSelection <= 0f)
                {
                    pendingBurnSelection = -1f;
                    ShowSelection(true);
                }
            }

            foreach (var effect in normalParticles)
                effect.Tick(delta);
            foreach (var effect in burnParticles)
                effect.Tick(delta);
            useParticles.Tick(delta);
        }

        internal void AttachSimulation(BattleSimulationPreview simulation, bool online = false)
        {
            Simulation = simulation;
            startPreview.gameObject.SetActive(false);
            onlineBattle = online;
            pause.interactable = !online;
            if (online)
            {
                pause.gameObject.SetActive(false);
                auto.gameObject.SetActive(false);
            }
        }

        private Func<Task> returnFromBattle;
        private CancellationTokenSource panelLifetime;
        internal bool ExitPending => dungeonPause?.Commanding == true;

        // 无参数，返回 void。战斗已进入结算或连接已终止时，撤销聊天、帮助及失效的退出操作。
        internal void CloseBattlePanels()
        {
            if (dungeonPause?.IsOpen == true) dungeonPause.Hide();
            var lifetime = panelLifetime;
            if (lifetime == null) return;
            panelLifetime = null;
            lifetime.Cancel();
            Simulation.ShowPanel(false);
        }

        // actions 是本场入口，dungeon 表示可使用副本帮助，返回 void。所有弹板共用一次打开保护。
        internal void ConfigureActions(BattleHudActions actions, bool dungeon)
        {
            returnFromBattle = actions.Return;
            BindPanel("Chat", actions.Chat);
            if (dungeon) BindPanel("Help", actions.Help);
        }

        // name 是旧预制图标名称，open 接收战斗画布和作用域令牌，任务结束恢复操作。返回 void。
        private void BindPanel(string name, Func<Transform, CancellationToken, Task> open)
        {
            if (open == null) return;
            var button = BattleHud.TopButton(hud, name);
            var graphic = button.targetGraphic;
            bool raycast = graphic.raycastTarget;
            graphic.raycastTarget = true;
            var token = scope.Token;
            async void Click()
            {
                if (panelLifetime != null || dungeonPause?.IsOpen == true || leaving ||
                    token.IsCancellationRequested || !Simulation.CanUseTopControls) return;
                using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
                panelLifetime = lifetime;
                try
                {
                    Simulation.ShowPanel(true);
                    await open(hud.transform, lifetime.Token);
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                catch (Exception error) { Debug.LogWarning("Battle " + name + ": " + error.GetType().Name); }
                finally
                {
                    if (panelLifetime == lifetime)
                    {
                        panelLifetime = null;
                        if (!token.IsCancellationRequested) Simulation.ShowPanel(false);
                    }
                }
            }
            Bind(button, Click);
            scope.Add(() => { if (graphic) graphic.raycastTarget = raycast; });
        }

        // art 提供暂停预制，context 提供副本操作，label 解析通用文案。仅竞技场闯关传 tower 会话和 copy 文案。返回 void。
        internal void ConfigureSinglePlayerPause(DungeonWaveArt art, DungeonBattleUi context, Func<string,string> label,
            BattleOnlineSession tower = null, BattleOnlineTransitionAssets.Copy copy = null)
        {
            if(Simulation==null||!art||!art.pausePrefab)throw new InvalidOperationException("Dungeon controls require their scene-owned authored prefab.");
            dungeonPause=new DungeonPauseBinder(hud.transform,art.pausePrefab,label,Simulation.ShowPanel,context)
            {
                CanExit = () => Simulation.Snapshot.Outcome == BattleOutcome.InProgress && !Simulation.ConnectionEnded
            };
            scope.Add(dungeonPause.Dispose);pause.gameObject.SetActive(true);pause.interactable=true;
            if (tower != null) dungeonPause.ConfigureTower(tower, copy);
            auto.gameObject.SetActive(true);
            auto.interactable = Simulation.Snapshot.Outcome == BattleOutcome.InProgress;
        }

        internal void ShowOnlineReturn(Sprite normal = null, Sprite pressed = null)
        {
            if (!onlineBattle) return;
            if (normal || pressed)
            {
                if (!normal || !pressed) throw new ArgumentException("Online return artwork requires both source states.");
                var image = pause.targetGraphic as Image;
                if (!image) throw new InvalidOperationException("The online return button must retain its existing Image.");
                if (!returnArtworkApplied)
                {
                    var previousSprite = image.sprite;
                    var previousOverride = image.overrideSprite;
                    var previousState = pause.spriteState;
                    var previousTransition = pause.transition;
                    scope.Add(() =>
                    {
                        if (!pause || !image) return;
                        image.sprite = previousSprite;
                        pause.spriteState = previousState;
                        pause.transition = previousTransition;
                        image.overrideSprite = previousOverride;
                    });
                    returnArtworkApplied = true;
                }
                image.sprite = normal;
                image.overrideSprite = null;
                pause.spriteState = new SpriteState { highlightedSprite = normal, pressedSprite = pressed,
                    selectedSprite = normal, disabledSprite = normal };
                pause.transition = Selectable.Transition.SpriteSwap;
            }
            pause.gameObject.SetActive(true);
            pause.interactable = true;
        }

        internal void SetAutoInteractable(bool interactable) => auto.interactable = interactable;

        internal void ConfigureReplayMenu(ReplayBattleSession replay, Func<string, string> label, ReplayBarBinder bar)
        {
            ShowOnlineReturn();
            pause.onClick.RemoveListener(PauseBattle);
            var pauseCanvas = pause.GetComponent<Canvas>();
            int previousOrder = pauseCanvas.sortingOrder;
            pauseCanvas.sortingOrder = ReplayBar.OverlayOrder;
            replay.Scope.Add(() =>
            {
                if (pauseCanvas) pauseCanvas.sortingOrder = previousOrder;
            });
            var options = bar.Options;
            var speed = options.Restart;
            bool wasPaused = false;
            options.Title.text = label("record.pause");
            BattleHud.PauseControls.SetCaption(options.Abandon, label("record.exit"));
            BattleHud.PauseControls.SetCaption(options.Close, label("record.dismiss"));
            pause.BindBack(replay.Scope, () =>
            {
                wasPaused = replay.Clock.Paused;
                SetPaused(true);
                BattleHud.PauseControls.SetCaption(options.Resume, label(wasPaused ? "record.replay.back" : "record.resume"));
                PaintSpeed();
                bar.ShowOptions(true);
                return Task.CompletedTask;
            });
            options.Resume.BindBack(replay.Scope, CloseOptions);
            options.Close.BindBack(replay.Scope, CloseOptions);
            speed.BindBack(replay.Scope, () =>
            {
                replay.Clock.Speed = replay.Clock.Speed == 4 ? 1 : 2 * replay.Clock.Speed;
                PaintSpeed();
                return Task.CompletedTask;
            });
            options.Abandon.BindBack(replay.Scope, BattleOnlineLaunch.ExitAsync);

            Task CloseOptions()
            {
                bar.ShowOptions(false);
                SetPaused(wasPaused);
                return Task.CompletedTask;
            }

            void SetPaused(bool pauseValue)
            {
                replay.Clock.Paused = pauseValue;
                Simulation.SetPaused(pauseValue);
            }

            void PaintSpeed() => BattleHud.PauseControls.SetCaption(speed,
                string.Format(CultureInfo.InvariantCulture, label("record.waitSpeed"), replay.Clock.Speed));
        }

        // enabled 表示自动开关，返回 void。只移动图案，中心 A 与按钮的实际点击矩形保持静止。
        internal void SetAutoEnabled(bool enabled)
        {
            if (!(auto.targetGraphic is Image source)) return;
            if (enabled && !autoArrows)
            {
                var item = new GameObject("AutoArrows", typeof(RectTransform), typeof(Image));
                autoArrows = item.GetComponent<Image>();
                var rect = autoArrows.rectTransform;
                rect.SetParent(auto.transform, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                autoArrows.raycastTarget = false;
                autoArrows.sprite = source.sprite;
                autoArrows.preserveAspect = true;
                scope.Add(() =>
                {
                    if (!item) return;
                    item.SetActive(false);
                    UnityEngine.Object.Destroy(item);
                });
            }
            autoDegrees = 0f;
            if (autoArrows)
            {
                autoArrows.rectTransform.localRotation = Quaternion.identity;
                autoArrows.gameObject.SetActive(enabled);
            }
            source.color = enabled ? Color.clear : Color.white;
        }

        // 处理战斗中的暂停或返回按钮。无参数，返回 void。结算确认单独走联机退出流程。
        internal void PauseBattle()
        {
            if (panelLifetime != null || leaving) return;
            // 只有被服务端明确终止的会话保留原先直接返回入口。暂时断线时仍等待服务端确认。
            if(dungeonPause!=null && !Simulation.ConnectionEnded)
            {
                if (!dungeonPause.IsOpen && Simulation.CanUseTopControls)
                    dungeonPause.Show();
                return;
            }
            if (onlineBattle)
            {
                LeaveOnlineBattle();
                return;
            }
            if (Simulation == null || Simulation.IsPaused) return;
            Simulation.SetPaused(true);
            pauseControls.Show(true);
        }

        // 无参数，返回 void。异步通知原入口并卸载战斗，忽略重复点击，退出失败后允许重试。
        internal async void LeaveOnlineBattle()
        {
            if (!onlineBattle || leaving) return;
            leaving = true;
            try { await (returnFromBattle != null ? returnFromBattle() : BattleOnlineLaunch.ExitAsync()); }
            catch (Exception error)
            {
                Debug.LogException(error);
                leaving = false;
            }
        }

        internal void ResumeBattle()
        {
            if(dungeonPause!=null){dungeonPause.Hide();return;}
            if (Simulation == null) return;
            Simulation.SetPaused(false);
            pauseControls.Show(false);
        }

        internal void SetSimulationSelection(int index)
        {
            if (armed) SetArmed(false);
            SelectSkill(index);
        }

        internal void ArmSimulationBurn(int index)
        {
            burnSkillIndex = index;
            introEffect.Root.transform.SetParent(skills[index].transform, false);
            ToggleBurn();
        }

        internal void CancelSimulationBurn() => ToggleBurn();

        private void ToggleBurn()
        {
            if (armed)
            {
                SetArmed(false);
                useEffect.Root.SetActive(false);
                useParticles.Stop();
                ShowSelection(false);
                return;
            }
            ClearSelection();
            selected = burnSkillIndex;
            SetArmed(true);
            Play(useEffect, "animation", false);
            useParticles.Play();
            Play(introEffect, "on_intro", false);
            pendingBurnSelection = BurnSelectionDelay;
        }

        private void SelectSkill(int index)
        {
            if (armed) return;
            ClearSelection();
            selected = index;
            ShowSelection(false);
        }

        private void SetArmed(bool value)
        {
            armed = value;
            SetBurnArtwork(value);
            if (Simulation == null)
                for (int index = 0; index < skills.Length; index++)
                {
                    skills[index].interactable = !value || index == burnSkillIndex;
                    skills[index].targetGraphic.color = skills[index].interactable
                        ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);
                }
            Play(buttonEffect, value ? "cancel_loop" : "burn_loop", true);
            if (value)
                return;

            pendingBurnSelection = -1f;
            introEffect.Root.SetActive(false);
            selectionEffect.Root.SetActive(false);
            foreach (var effect in burnParticles)
                effect.Stop();
        }

        private void SetBurnArtwork(bool cancel)
        {
            // Reset a pressed override before swapping the normal and pressed artwork.
            burnImage.overrideSprite = null;
            burnImage.sprite = cancel ? cancelNormal : burnNormal;
            var state = burn.spriteState;
            state.pressedSprite = cancel ? cancelPressed : burnPressed;
            burn.spriteState = state;
        }

        private void UpdateBurnButtonVisual()
        {
            // The Spine animation already contains the button and its caption.
            // Keep the static Image as the raycast target and reveal its art only while pressed.
            bool pressed = burnImage.overrideSprite == burn.spriteState.pressedSprite;
            burnImage.canvasRenderer.SetAlpha(pressed ? 1f : 0f);
            buttonEffect.Root.SetActive(!pressed && (Simulation == null || burn.interactable));
        }

        private void ShowSelection(bool burnSelection)
        {
            int index = burnSelection ? burnSkillIndex : selected;
            if (index < 0)
                return;

            Transform anchor = skills[index].transform;
            selectionEffect.Root.transform.SetParent(anchor, false);
            particleAnchor.SetParent(anchor, false);
            if (!burnSelection)
                selectedArtwork[index].gameObject.SetActive(true);
            Play(selectionEffect, burnSelection ? "burn" : "normal", true);
            foreach (var effect in burnSelection ? burnParticles : normalParticles)
                effect.Play();
        }

        private void ClearSelection()
        {
            if (selected >= 0)
                selectedArtwork[selected].gameObject.SetActive(false);
            selectionEffect.Root.SetActive(false);
            foreach (var effect in normalParticles)
                effect.Stop();
        }

        private ISkeletonPlayer Create(SpineEffect effect, Transform parent, string name, int sortingOrder, float scale = EffectScale)
        {
            var player = effect.Create(parent, name, scale, sortingOrder);
            scope.Add(player.Dispose);
            return player;
        }

        private void Bind(GameButton button, UnityAction listener)
        {
            button.onClick.AddListener(listener);
            scope.Add(() =>
            {
                if (button)
                    button.onClick.RemoveListener(listener);
            });
        }

        private static void Play(ISkeletonPlayer player, string animation, bool loop)
        {
            player.Play(animation, loop);
            player.Root.SetActive(true);
        }

        private static void TickOneShot(ISkeletonPlayer player, float delta)
        {
            if (!player.Root.activeSelf)
                return;
            player.Tick(delta);
            if (player.Time >= player.Duration)
                player.Root.SetActive(false);
        }

        public void Dispose() => scope.Dispose();
    }
}
