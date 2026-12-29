using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Arena
{
    // 同一选人页面只保留一名英雄的语音库。预选可以准备资源，只有服务端确认的新增选择可以发声。
    internal sealed class ArenaPickVoice
    {
        // 录像中锁定闪光领先日语首个音节约三分之一秒，留出原生混音器和语音片头的时间。
        private const double LockToVoice = .30d;
        private readonly IAssetService assets;
        private BindingScope lifetime;
        private BattleSkillPreviewDefinition.PreviewAudio audio;
        private string candidate, hero;
        private bool confirmed;
        private double warmAt, deadline, releaseAfter, playAt;

        // assets 为 IAssetService。构造时只保存引用，尚未选人时不加载资源。
        internal ArenaPickVoice(IAssetService assets) => this.assets = assets;

        // preview 是预选编号，battle 为预载的战斗，token 随页面取消。返回 void，只在锁定闪光后启动一次。
        internal void Tick(string preview, BattleOnlineLaunch.Preparation battle, CancellationToken token)
        {
            if (assets == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (lifetime != null)
            {
                if (now >= deadline || token.IsCancellationRequested) Stop();
                else if (audio != null)
                {
                    if (confirmed && now >= playAt)
                    {
                        audio.PlayTurnReady(hero);
                        playAt = double.PositiveInfinity;
                        releaseAfter = now + 3d;
                        deadline = now + 8d;
                    }
                    audio.Tick();
                }
            }
            if (candidate != preview)
            {
                candidate = preview;
                warmAt = now + .2d;
                if (!confirmed && hero != preview) Release();
            }
            if (string.IsNullOrEmpty(preview) || now < warmAt || now < releaseAfter || token.IsCancellationRequested) return;
            warmAt = double.PositiveInfinity;
            if (preview != hero) Prepare(preview, battle, token);
        }

        // id 为本手锁定的英雄，跨多手补帧或非选人阶段传空。battle 与 token 分别为预载入口和页面令牌。返回 void。
        internal void Confirm(string id, BattleOnlineLaunch.Preparation battle, CancellationToken token)
        {
            candidate = null;
            if (assets == null || token.IsCancellationRequested || string.IsNullOrEmpty(id)) { Stop(); return; }
            double lockedAt = Time.realtimeSinceStartupAsDouble;
            if (hero != id || confirmed) Prepare(id, battle, token);
            if (lifetime == null) return;
            confirmed = true;
            playAt = lockedAt + LockToVoice;
            // 等候锁定反馈期间，下一位的普通预选不能抢占，下一次正式锁定则可立即替换。
            releaseAfter = double.PositiveInfinity;
        }

        // id 是待准备的英雄编号，battle 优先复用战斗场景资源，token 是页面令牌。返回 void，加载不阻塞选人。
        private void Prepare(string id, BattleOnlineLaunch.Preparation battle, CancellationToken token)
        {
            Release();
            hero = id;
            lifetime = new BindingScope(token);
            deadline = Time.realtimeSinceStartupAsDouble + 2d;
            _ = LoadAsync(id, battle, lifetime);
        }

        // id 为英雄编号，battle 是可选的战斗预载，owner 持有本手资源。返回 Task，关窗或换人后不补播。
        private async Task LoadAsync(string id, BattleOnlineLaunch.Preparation battle, BindingScope owner)
        {
            try
            {
                BattleSkillPreviewDefinition.PreviewAudio prepared;
                if (battle != null)
                    prepared = await battle.PreparePickAudioAsync(id, owner.Token);
                else
                {
                    var stage = await assets.LoadAsync<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StageAddress, owner);
                    owner.Token.ThrowIfCancellationRequested();
                    prepared = stage ? await stage.PreparePickAudioAsync(id, owner.Token) : null;
                }
                if (prepared == null) return;
                owner.Add(prepared.Dispose);
                if (owner != lifetime || owner.Token.IsCancellationRequested || Time.realtimeSinceStartupAsDouble >= deadline) return;
                audio = prepared;
                deadline = double.PositiveInfinity;
            }
            catch (OperationCanceledException) when (owner.Token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!owner.Token.IsCancellationRequested) Debug.LogWarning("ASTRAL_DRAFT_VOICE " + id + " " + error.Message);
            }
            finally
            {
                if (owner == lifetime && audio == null) Release();
            }
        }

        // 无参数，返回 void。交接战斗、关闭页面或补回多手历史时，清空尚未启动的预读。
        internal void Stop()
        {
            candidate = null;
            Release();
        }

        // 无参数，返回 void。先移除所有权，再取消旧请求和释放其播放器，避免异步完成时覆盖新的一手。
        private void Release()
        {
            var previous = lifetime;
            lifetime = null;
            audio = null;
            hero = null;
            confirmed = false;
            releaseAfter = 0d;
            previous?.Dispose();
        }
    }
}
