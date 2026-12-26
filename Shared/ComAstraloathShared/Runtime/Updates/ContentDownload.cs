using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Shared.Updates
{
    public sealed partial class ContentUpdater
    {
        private const int TransferAttempts = 3;

        // uri 为 Uri 类型的资源地址。返回 void，不符合 HTTPS 或本机回环规则时抛错。
        private static void RequireHttpUri(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) ||
                (uri.Scheme != Uri.UriSchemeHttps && (uri.Scheme != Uri.UriSchemeHttp || !uri.IsLoopback)))
                throw new ArgumentException("Content endpoints must use HTTPS or loopback HTTP.");
        }

        // 仅在网络读写处判断。error 为 Exception，token 为外部 CancellationToken。返回 bool，表示可否重试该网络中断。
        private static bool Interrupted(Exception error, CancellationToken token)
        {
            if (token.IsCancellationRequested) return false;
            for (Exception cause = error; cause != null; cause = cause.InnerException)
                if (cause is AuthenticationException || cause is WebException web &&
                    (web.Status == WebExceptionStatus.TrustFailure || web.Status == WebExceptionStatus.SecureChannelFailure))
                    return false;
            return error is HttpRequestException || error is IOException || error is OperationCanceledException || error is TimeoutException;
        }

        // uri 为 Uri 请求地址，offset 为 long 已落盘字节，attempt 为 int 从 1 起的尝试次数。
        // token 为外部 CancellationToken，deadline 为此次请求的 CancellationTokenSource。
        // 返回 Task<HttpResponseMessage>，非空响应由调用方释放，null 表示已释放失败响应且允许下一次尝试。
        private async Task<HttpResponseMessage> OpenTransferAsync(Uri uri, long offset, int attempt,
            CancellationToken token, CancellationTokenSource deadline)
        {
            token.ThrowIfCancellationRequested();
            if (attempt > 1) await Task.Delay(attempt == 2 ? 250 : 500, token).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (attempt < TransferAttempts && Interrupted(error, token))
            {
                return null;
            }

            if (attempt < TransferAttempts && (response.StatusCode == HttpStatusCode.RequestTimeout ||
                response.StatusCode == HttpStatusCode.BadGateway || response.StatusCode == HttpStatusCode.ServiceUnavailable ||
                response.StatusCode == HttpStatusCode.GatewayTimeout))
            {
                response.Dispose();
                return null;
            }
            return response;
        }

        // uri 为 Uri 清单或签名地址，maximum 为 int 字节上限，token 为 CancellationToken。
        // 返回 Task<byte[]>，完成后交给验签器。网络中断时整份重取，不拼接不同响应。
        private async Task<byte[]> FetchAsync(Uri uri, int maximum, CancellationToken token)
        {
            // 多人共享带宽时清单可能持续传输超过 30 秒。逐片重置空闲时限，所有尝试共用两分钟预算。
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(TimeSpan.FromMinutes(2));
            for (int attempt = 1; ; attempt++)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                using var response = await OpenTransferAsync(uri, 0, attempt, budget.Token, deadline).ConfigureAwait(false);
                if (response == null) continue;
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > maximum)
                    throw new InvalidDataException("Content metadata exceeds its size limit.");
                try
                {
                    using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    using var output = new MemoryStream();
                    var buffer = new byte[8192];
                    while (true)
                    {
                        deadline.CancelAfter(TimeSpan.FromSeconds(30));
                        int read = await source.ReadAsync(buffer, 0, buffer.Length, deadline.Token).ConfigureAwait(false);
                        if (read == 0) return output.ToArray();
                        if (output.Length + read > maximum)
                            throw new InvalidDataException("Content metadata exceeds its size limit.");
                        output.Write(buffer, 0, read);
                    }
                }
                catch (Exception error) when (attempt < TransferAttempts && Interrupted(error, budget.Token))
                {
                    // 下一轮先释放本次请求与缓冲区，再按退避时长重试。
                }
            }
        }

        // uri 为 Uri 载荷地址，local 为 string 暂存路径，entry 为 ContentEntry 签名条目，
        // token 为 CancellationToken，progress 为 Action<long> 单文件绝对字节进度。返回 Task，完成表示长度正确且已写盘。
        private async Task DownloadAsync(Uri uri, string local, ContentEntry entry, CancellationToken token, Action<long> progress)
        {
            for (int attempt = 1; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                long offset = File.Exists(local) ? new FileInfo(local).Length : 0;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(60));
                using var response = await OpenTransferAsync(uri, offset, attempt, token, deadline).ConfigureAwait(false);
                if (response == null) continue;
                if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    var range = response.Content.Headers.ContentRange;
                    if (offset == 0 || range == null || range.Unit != "bytes" ||
                        range.From != offset || range.To != entry.Size - 1 || range.Length != entry.Size)
                        throw new InvalidDataException("Invalid Content-Range: " + entry.Path);
                }
                else if (response.StatusCode == HttpStatusCode.OK && response.Content.Headers.ContentRange == null)
                {
                    offset = 0;
                }
                else
                {
                    throw new InvalidDataException("Unexpected content HTTP status: " + response.StatusCode);
                }
                progress?.Invoke(offset);
                if (response.Content.Headers.ContentLength is long length && length != entry.Size - offset)
                    throw new InvalidDataException("Payload length differs from the signed size: " + entry.Path);

                Stream stream;
                try { stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false); }
                catch (Exception error) when (attempt < TransferAttempts && Interrupted(error, token)) { continue; }
                using var source = stream;
                using var output = new FileStream(local, offset == 0 ? FileMode.Create : FileMode.Append,
                    FileAccess.Write, FileShare.None, 65536, true);
                var buffer = new byte[65536];
                long received = offset;
                while (true)
                {
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer, 0, buffer.Length, deadline.Token).ConfigureAwait(false);
                    }
                    catch (Exception error) when (attempt < TransferAttempts && received < entry.Size && Interrupted(error, token))
                    {
                        // 退出本轮会关闭并刷新文件。下一轮从实际文件长度继续，磁盘异常不参与重试。
                        break;
                    }
                    catch (IOException exception)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        throw new InvalidDataException("Payload was interrupted: " + entry.Path, exception);
                    }
                    if (read == 0)
                    {
                        output.Flush(true);
                        if (received != entry.Size)
                            throw new InvalidDataException("Payload was truncated: " + entry.Path);
                        return;
                    }
                    if (received + read > entry.Size)
                        throw new InvalidDataException("Payload exceeded the signed size: " + entry.Path);
                    await output.WriteAsync(buffer, 0, read, deadline.Token).ConfigureAwait(false);
                    received += read;
                    progress?.Invoke(received);
                    deadline.CancelAfter(TimeSpan.FromSeconds(60));
                }
            }
        }
    }
}
