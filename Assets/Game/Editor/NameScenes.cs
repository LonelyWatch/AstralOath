using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class NameScenes
    {
        public static SceneAsset playModeStartScene { get => EditorSceneManager.playModeStartScene; set => EditorSceneManager.playModeStartScene = value; }
        public static int previewSceneCount => EditorSceneManager.previewSceneCount;
        public static Scene OpenScene(string path, OpenSceneMode mode = OpenSceneMode.Single) => EditorSceneManager.OpenScene(AssetNamePaths.ResolveAsset(path), mode);
        public static bool SaveScene(Scene scene, string dstScenePath = "", bool saveAsCopy = false) => EditorSceneManager.SaveScene(scene, AssetNamePaths.ResolveAsset(dstScenePath), saveAsCopy);
        public static Scene NewScene(NewSceneSetup setup, NewSceneMode mode) => EditorSceneManager.NewScene(setup, mode);
        public static Scene NewPreviewScene() => EditorSceneManager.NewPreviewScene();
        public static bool IsPreviewScene(Scene scene) => EditorSceneManager.IsPreviewScene(scene);
        public static Scene LoadSceneInPlayMode(string path, LoadSceneParameters parameters) => EditorSceneManager.LoadSceneInPlayMode(AssetNamePaths.ResolveAsset(path), parameters);
        public static AsyncOperation LoadSceneAsyncInPlayMode(string path, LoadSceneParameters parameters) => EditorSceneManager.LoadSceneAsyncInPlayMode(AssetNamePaths.ResolveAsset(path), parameters);
        public static bool CloseScene(Scene scene, bool removeScene) => EditorSceneManager.CloseScene(scene, removeScene);
        public static void ClosePreviewScene(Scene scene) => EditorSceneManager.ClosePreviewScene(scene);
        public static bool SaveCurrentModifiedScenesIfUserWantsTo() => EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
    }
}
