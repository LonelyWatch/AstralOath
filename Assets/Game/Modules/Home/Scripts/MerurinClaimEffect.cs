using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // Canvas mesh for the additive region quads and star emitters in ui_calendar_eff.cfx.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MerurinClaimEffect : MaskableGraphic
    {
        [SerializeField] private Texture2D atlas;
        [SerializeField] private TextAsset animationFrames;
        private Vector2[][] regions;
        private int[] frameOffsets;
        private BinaryReader reader;
        private int fps, frame;
        private float elapsed;
        private float sourceWidth;
        private bool calendarLight;
        private RectTransform origin;
        private GameObject pendingStamp;
        public override Texture mainTexture => atlas;

        public void Configure(Texture2D texture, TextAsset frames)
        {
            atlas = texture;
            animationFrames = frames;
            raycastTarget = false;
        }

        // 播放梅露铃签到光效。参数 rewardedItem 是当天物品框，stamp 是领取标记。返回 void，使用签到图集对应的分层亮度。
        public void Play(RectTransform rewardedItem, GameObject stamp)
        {
            Play(rewardedItem,120f*2.24f,stamp);
            calendarLight=true;
        }

        // 播放指定帧表。参数 target 是特效锚点，authoredWidth 是原始图宽，stamp 是可选领取标记。返回 void，初始化逐帧播放。
        public void Play(RectTransform target,float authoredWidth,GameObject stamp=null)
        {
            Stop();
            calendarLight=false;
            reader = new BinaryReader(new MemoryStream(animationFrames.bytes, false));
            fps = reader.ReadInt32();
            frameOffsets = new int[reader.ReadInt32()];
            regions = new Vector2[reader.ReadInt32()][];
            for (int i = 0; i < regions.Length; i++)
                regions[i] = new[] { ReadVector(), ReadVector(), ReadVector(), ReadVector() };
            for (int i = 0; i < frameOffsets.Length; i++)
            {
                frameOffsets[i] = checked((int)reader.BaseStream.Position);
                // region index, RGBA and three two-dimensional vectors per quad.
                int quads = reader.ReadUInt16();
                reader.BaseStream.Seek(29L * quads, SeekOrigin.Current);
            }
            origin = target;
            sourceWidth=authoredWidth;
            pendingStamp = stamp;
            if(pendingStamp)pendingStamp.SetActive(false);
            frame = 0;
            elapsed = 0f;
            enabled = true;
            SetVerticesDirty();
        }

        private Vector2 ReadVector() => new Vector2(reader.ReadSingle(), reader.ReadSingle());

        private void Update()
        {
            if (frameOffsets == null) return;
            // The calendar and character textures can finish uploading on the first rendered frame.
            // Keep the authored flash visible through that stall, then follow unscaled playback.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 2f / fps);
            int next = (int)(elapsed * fps);
            // The gold flash reaches full intensity in source frame 11.
            if (next >= 11 && pendingStamp) RevealStamp();
            if (next >= frameOffsets.Length) { Stop(); return; }
            if (next == frame) return;
            frame = next;
            SetVerticesDirty();
        }

        // 将当前帧的各层绘制在物品中心。参数 mesh 是 Canvas 提供的网格缓存。返回 void，仅写入本帧顶点及三角形。
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!origin || reader == null) return;
            Vector2 center = rectTransform.InverseTransformPoint(origin.TransformPoint(origin.rect.center));
            Vector2 right = rectTransform.InverseTransformVector(origin.TransformVector(Vector3.right));
            // The original icon_g3 frame is 120 pixels wide with its authored 2.24x attachment scale.
            float scale = right.magnitude * origin.rect.width / sourceWidth;
            reader.BaseStream.Position = frameOffsets[frame];
            int quads = reader.ReadUInt16();
            Color instanceTint=color;
            for (int i = 0; i < quads; i++)
            {
                var region = reader.ReadByte();
                var uv = regions[region];
                var sourceTint=new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
                // UiCalendarEff 的区域 0 是覆盖多格的柔光，区域 2 是纯白实心板。保留原来的边线、十字星与粒子亮度。
                if (calendarLight && (region==0 || region==2))
                    sourceTint.a=(byte)Mathf.RoundToInt(sourceTint.a*(region==0 ? .17f : .06f));
                Color32 tint=(Color)sourceTint*instanceTint;
                var a = center + ReadVector() * scale;
                var ab = ReadVector() * scale;
                var ad = ReadVector() * scale;
                int first = mesh.currentVertCount;
                mesh.AddVert(a, tint, uv[0]);
                mesh.AddVert(a + ab, tint, uv[1]);
                mesh.AddVert(a + ab + ad, tint, uv[2]);
                mesh.AddVert(a + ad, tint, uv[3]);
                mesh.AddTriangle(first, first+1, first+2);
                mesh.AddTriangle(first, first+2, first+3);
            }
        }

        public void Stop()
        {
            if (this) enabled = false;
            RevealStamp();
            origin = null;
            reader?.Dispose();
            reader = null;
            frameOffsets = null;
            regions = null;
        }

        private void RevealStamp()
        {
            if (pendingStamp) pendingStamp.SetActive(true);
            pendingStamp = null;
        }

        protected override void OnDestroy()
        {
            reader?.Dispose();
            base.OnDestroy();
        }
    }
}
