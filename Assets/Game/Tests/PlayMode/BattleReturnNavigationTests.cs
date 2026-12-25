using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public class BattleReturnNavigationTests
    {
        private sealed class SceneHandle : ILoadedScene
        {
            public Scene Scene { get; }
            internal SceneHandle(Scene scene) => Scene = scene;
            public async Task UnloadAsync()
            {
                var unloading = SceneManager.UnloadSceneAsync(Scene);
                while (!unloading.isDone) await Task.Yield();
            }
        }

        [UnityTest] public IEnumerator ReturningHostNeverExposesDraftWhileLeavingTheRoom() => Return(false);
        [UnityTest] public IEnumerator ReturningGuestCanRestoreAnExistingRoomWithoutDraftFlash() => Return(true);

        private sealed class Admission : HttpMessageHandler
        {
            internal HttpStatusCode Reply;
            internal readonly List<string> Requests = new();

            // request（HttpRequestMessage）是模拟战请求，token（CancellationToken）控制网络超时与页面取消。
            // 返回 Task<HttpResponseMessage>，模拟没有在场房间或资格不足的响应。
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Requests.Add(request.Method + " " + request.RequestUri.AbsolutePath);
                return Task.FromResult(new HttpResponseMessage(Reply)
                {
                    Content = new StringContent(Reply == HttpStatusCode.Forbidden ? "{\"code\":\"simulation_locked\"}" : "")
                });
            }
        }

        // 无参数，返回 IEnumerator。按真实导航选择返回页，复验来源与服务端资格，不能先打开目录再处理 403。
        [UnityTest, Timeout(10000)]
        public IEnumerator BattleRecordsReturnToTheirEntryAndRecheckSimulationAdmission()
        {
            var route = typeof(StartupNavigation).GetMethod("ReturnToArenaAsync", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(route, Is.Not.Null, "战斗记录需要区分普通竞技场和模拟战入口。");
            using var owner = new CancellationTokenSource();
            var server = new Admission();
            using var api = new ArenaApi(new Uri("http://localhost/"), owner.Token,
                new GameAccountSession("test", "local", "Local", "c1001"), server);
            var pages = new List<string>();
            Func<Task> tower = () => { pages.Add("tower"); return Task.CompletedTask; };
            Func<ArenaRoomState, Task> directory = state => { pages.Add(state == null ? "simulation" : "room"); return Task.CompletedTask; };
            foreach (var step in new[]
            {
                (simulation: false, reply: HttpStatusCode.NoContent, expected: "tower"),
                (simulation: true, reply: HttpStatusCode.NoContent, expected: "simulation"),
                (simulation: true, reply: HttpStatusCode.Forbidden, expected: "tower"),
                (simulation: false, reply: HttpStatusCode.Forbidden, expected: "tower")
            })
            {
                pages.Clear();
                server.Requests.Clear();
                server.Reply = step.reply;
                var task = (Task)route.Invoke(null, new object[] { step.simulation, api, tower, directory, owner.Token });
                yield return new WaitUntil(() => task.IsCompleted);
                task.GetAwaiter().GetResult();
                Assert.That(pages, Is.EqualTo(new[] { step.expected }));
                Assert.That(server.Requests, Is.EqualTo(step.simulation ? new[] { "GET /api/arena/rooms/current" } : Array.Empty<string>()));
            }
            pages.Clear();
            owner.Cancel();
            var canceled = (Task)route.Invoke(null, new object[] { true, api, tower, directory, owner.Token });
            yield return new WaitUntil(() => canceled.IsCompleted);
            Assert.That(canceled.IsCanceled, Is.True);
            Assert.That(pages, Is.Empty);
        }

        private static IEnumerator Return(bool recoverRoom)
        {
            var type = typeof(BattleOnlineLaunch);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            var previous = SceneManager.GetActiveScene();
            var home = SceneManager.CreateScene("Return home");
            var battle = SceneManager.CreateScene("Return battle");
            var roomUi = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Home canvas"), typeof(Canvas)).GetComponent<Canvas>();
            SceneManager.MoveGameObjectToScene(roomUi.gameObject, home);
            var draft = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Previously displayed draft"));
            draft.transform.SetParent(roomUi.transform);
            var destination = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(recoverRoom ? "Arena room" : "Arena directory"));
            destination.transform.SetParent(roomUi.transform);
            destination.SetActive(false);
            SceneManager.SetActiveScene(battle);
            type.GetField("home", flags).SetValue(null, home);
            type.GetField("onlineScene", flags).SetValue(null, battle);
            type.GetField("sceneHandle", flags).SetValue(null, new SceneHandle(battle));
            ((List<Behaviour>)type.GetField("SuspendedHome", flags).GetValue(null)).Add(roomUi);
            roomUi.enabled = false;
            var leaveStarted = new TaskCompletionSource<bool>();
            var serviceResponse = new TaskCompletionSource<bool>();
            async Task PrepareDestination()
            {
                leaveStarted.SetResult(true);
                await serviceResponse.Task;
                draft.SetActive(false);
                destination.SetActive(true);
            }
            Func<Task> prepare = PrepareDestination;
            BattleOnlineLaunch.Returning += prepare;
            Task exit = null;
            try
            {
                exit = BattleOnlineLaunch.ExitAsync();
                yield return new WaitUntil(() => leaveStarted.Task.IsCompleted);
                yield return null;
                Assert.That(roomUi.enabled && draft.activeInHierarchy, Is.False, "The suspended canvas presented the previous draft during the pending room response.");
                Assert.That(exit.IsCompleted, Is.False, "Exit must include selection of the destination page.");
                serviceResponse.SetResult(true);
                yield return new WaitUntil(() => exit.IsCompleted);
                exit.GetAwaiter().GetResult();
                Assert.That(roomUi.enabled && destination.activeInHierarchy, Is.True);
                Assert.That(draft.activeInHierarchy, Is.False);
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(home));
            }
            finally
            {
                serviceResponse.TrySetResult(true);
                BattleOnlineLaunch.Returning -= prepare;
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (battle.IsValid() && battle.isLoaded) SceneManager.UnloadSceneAsync(battle);
                if (home.IsValid() && home.isLoaded) SceneManager.UnloadSceneAsync(home);
            }
        }
    }
}
