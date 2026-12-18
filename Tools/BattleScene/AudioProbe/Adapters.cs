using System.Text;
using System.Text.Json;
using AstralOath.Client.Core;
namespace UnityEngine
{
    public class Object { public string name; public static implicit operator bool(Object value) => value != null; }
    public sealed class TextAsset : Object
    {
        public byte[] bytes;
        public string text => Encoding.UTF8.GetString(bytes);
        public TextAsset(byte[] data, string name) { bytes = data; this.name = name; }
    }
    public static class JsonUtility
    {
        public static T FromJson<T>(string value) => JsonSerializer.Deserialize<T>(value,
            new JsonSerializerOptions { IncludeFields = true });
    }
    public static class Debug { public static void LogWarning(string value) => Console.WriteLine(value); }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { }
    }
    public static class Resources
    {
        public static string ProjectRoot;
        public static T Load<T>(string address) where T : Object => address == "SourceKeys"
            ? new TextAsset(File.ReadAllBytes(Path.Combine(ProjectRoot,
                "Assets/Game/Common/Resources/SourceKeys.json")), address) as T : null;
        public static void UnloadAsset(Object asset) { }
    }
}
// The FMOD probe never loads a scene. Scene identity is only needed to compile the warmup owner.
namespace UnityEngine.SceneManagement
{
    public readonly record struct Scene(int Handle)
    {
        public bool IsValid() => Handle != 0;
        public bool isLoaded => IsValid();
    }
}
// Render at unity gain independent of the editor's local player preferences.
namespace AstralOath.Client.Common
{
    public enum AudioBus { Battle, Voice }
    public static class ClientPreferences { public static float Gain(AudioBus _) => 1f; }
}
namespace UnityEngine.Scripting { [AttributeUsage(AttributeTargets.Class)] public sealed class PreserveAttribute : Attribute {} }
namespace AOT { [AttributeUsage(AttributeTargets.Method)] public sealed class MonoPInvokeCallbackAttribute : Attribute { public MonoPInvokeCallbackAttribute(Type type) {} } }
namespace AstralOath.Client.Core { public interface IAssetService { Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object; } }

namespace Unity.Profiling
{
    public sealed class ProfilerMarker
    {
        public ProfilerMarker(string name) { }
        public Scope Auto() => default;
        public readonly struct Scope : System.IDisposable { public void Dispose() { } }
    }
}
