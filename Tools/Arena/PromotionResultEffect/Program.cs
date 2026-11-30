using System.Text.Json;
using AstralOath.ThirdParty.Spine38;

if (args.Length != 3) throw new ArgumentException("Usage: PromotionResultEffect skeleton.json atlas frames.json");
using var atlasReader = File.OpenText(args[1]);
using var skeletonReader = File.OpenText(args[0]);
var atlas = new Atlas(atlasReader, "", new NoTextures());
var data = new SkeletonJson(atlas).ReadSkeletonData(skeletonReader);
var skeleton = new Skeleton(data);
var animation = data.FindAnimation("animation") ?? throw new InvalidDataException("Missing title effect animation.");
const int fps = 30;
var frames = new List<Layer[]>();
for (int frame = 0; frame <= MathF.Ceiling(animation.Duration * fps); frame++)
{
    skeleton.SetToSetupPose();
    animation.Apply(skeleton, -1, frame / (float)fps, false, null, 1, MixBlend.Setup, MixDirection.In);
    skeleton.UpdateWorldTransform();
    var layers = new List<Layer>();
    foreach (var slot in skeleton.DrawOrder)
    {
        if (slot.Attachment is not RegionAttachment region || slot.Data.BlendMode != BlendMode.Additive)
            throw new InvalidDataException($"Unexpected promotion title layer: {slot.Data.Name}.");
        var positions = new float[8];
        region.ComputeWorldVertices(slot.Bone, positions, 0);
        float[] color = [slot.R * region.R, slot.G * region.G, slot.B * region.B, slot.A * region.A];
        layers.Add(new Layer(positions, region.UVs, color, true));
    }
    frames.Add(layers.ToArray());
}
using var output = File.Create(args[2]);
JsonSerializer.Serialize(output, new { fps, duration = animation.Duration, frames });

sealed record Layer(float[] Positions, float[] UVs, float[] Color, bool Additive);
sealed class NoTextures : TextureLoader
{
    public void Load(AtlasPage page, string path) { }
    public void Unload(object texture) { }
}
