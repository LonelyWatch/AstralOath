using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene
{
    public sealed class SpectatorSeatException : InvalidOperationException
    { public SpectatorSeatException() : base("The current account occupies a match seat.") { } }

    public sealed class SpectatorApi : IDisposable
    {
        readonly Uri endpoint;
        readonly string bearer, presentation;
        readonly HttpClient http;
        readonly bool ownsClient;
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        readonly object lifecycle = new object();
        int disposed, pending;
        internal Uri Endpoint => endpoint;

        public SpectatorApi(Uri endpoint, string bearer, string presentationArchiveId, HttpMessageHandler transport = null)
            : this(endpoint, bearer, presentationArchiveId, transport, null) { }

        // A room and its observer belong to the same login. Reuse its configured
        // transport, while keeping request cancellation and the cursor independent.
        public static SpectatorApi ForLogin(Uri endpoint, string bearer, string presentationArchiveId, HttpClient client) =>
            new SpectatorApi(endpoint, bearer, presentationArchiveId, null, client ?? throw new ArgumentNullException(nameof(client)));

        private SpectatorApi(Uri endpoint, string bearer, string presentationArchiveId, HttpMessageHandler transport, HttpClient shared)
        {
            if (endpoint == null || !endpoint.IsAbsoluteUri || endpoint.Scheme != "http" && endpoint.Scheme != "https")
                throw new ArgumentException("Invalid spectator service endpoint.", nameof(endpoint));
            if (string.IsNullOrWhiteSpace(bearer) || string.IsNullOrWhiteSpace(presentationArchiveId))
                throw new ArgumentException("Spectator authentication and signed presentation are required.");
            this.endpoint = endpoint;
            this.bearer = bearer;
            presentation = presentationArchiveId;
            ownsClient = shared == null;
            http = shared ?? new HttpClient(transport ?? new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !endpoint.IsLoopback })
            { MaxResponseContentBufferSize = 2 * 1024 * 1024, Timeout = Timeout.InfiniteTimeSpan };
        }

        public async Task<SpectatorState> ReadAsync(string roomId, string expectedDraftId, ulong after, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(SpectatorApi));
            if (string.IsNullOrEmpty(roomId)) throw new ArgumentException("A room identity is required.", nameof(roomId));
            CancellationTokenSource deadline;
            lock (lifecycle)
            {
                if (disposed != 0) throw new ObjectDisposedException(nameof(SpectatorApi));
                deadline = CancellationTokenSource.CreateLinkedTokenSource(token, closing.Token);
                pending++;
            }
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                string path = "/api/arena/rooms/" + Uri.EscapeDataString(roomId) + "/spectate?after=" + after.ToString(CultureInfo.InvariantCulture);
                if (expectedDraftId != null) path += "&draftId=" + Uri.EscapeDataString(expectedDraftId);
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, path));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                request.Headers.TryAddWithoutValidation("X-Astral-Presentation", presentation);
                request.Headers.TryAddWithoutValidation("Accept", "application/json");
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, deadline.Token).ConfigureAwait(false);
                deadline.Token.ThrowIfCancellationRequested();
                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    string denied = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                    string code = null;
                    try { code = (string)JObject.Parse(denied)["code"]; }
                    catch (JsonException) { }
                    if (code == "spectator_seated") throw new SpectatorSeatException();
                }
                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden ||
                    response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.Gone ||
                    response.StatusCode == HttpStatusCode.Conflict)
                    throw new InvalidDataException("The observed match or spectator access has ended.");
                if (!response.IsSuccessStatusCode) throw new IOException("Spectator service did not respond.");
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                deadline.Token.ThrowIfCancellationRequested();
                try { return new SpectatorState(JObject.Parse(json), roomId, expectedDraftId, presentation); }
                catch (Exception error) when (error is JsonException || error is InvalidCastException ||
                    error is FormatException || error is OverflowException || error is ArgumentException || error is InvalidOperationException)
                { throw new InvalidDataException("Spectator service returned invalid data.", error); }
            }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested && !closing.IsCancellationRequested)
            { throw new IOException("Spectator service did not respond before the deadline.", error); }
            catch (HttpRequestException error)
            {
                token.ThrowIfCancellationRequested();
                closing.Token.ThrowIfCancellationRequested();
                throw new IOException("Spectator service did not respond.", error);
            }
            finally
            {
                deadline.Dispose();
                lock (lifecycle) { if (--pending == 0 && disposed != 0) closing.Dispose(); }
            }
        }

        public void Dispose()
        {
            lock (lifecycle)
            {
                if (disposed != 0) return;
                disposed = 1;
                closing.Cancel();
                if (ownsClient) http.Dispose();
                if (pending == 0) closing.Dispose();
            }
        }
    }
}
