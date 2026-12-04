using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SPT.Common.Http;

namespace AmmoGraph.Client
{
    internal sealed class SptReferenceTransport : IReferenceTransport
    {
        const string Route = "/ammograph/client/v1/reference";
        // SPT creates this client for the authenticated launcher session and configures
        // its backend URI, session cookie and HTTPS handler.
        readonly SPT.Common.Http.Client sessionClient = RequestHandler.HttpClient;

        public async Task<ReferenceResponse> Fetch(string language, string tag, CancellationToken cancellation)
        {
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            using (var request = sessionClient.CreateNewHttpRequest(HttpMethod.Get, Route + "?locale=" + Uri.EscapeDataString(language)))
            {
                limit.CancelAfter(TimeSpan.FromSeconds(15));
                if (tag != null)
                    request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(tag));
                using (var response = await sessionClient.HttpClient.SendAsync(request,
                    HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false))
                {
                    int status = (int)response.StatusCode;
                    string revision = response.Headers.ETag?.ToString();
                    if (status != 200)
                        return new ReferenceResponse(status, revision);
                    if (response.Content.Headers.ContentLength > ReferenceDatasetService.MaximumResponseBytes ||
                        !string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid reference HTTP body");
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var bytes = new MemoryStream())
                    {
                        var buffer = new byte[16384];
                        int read;
                        while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, limit.Token).ConfigureAwait(false)) != 0)
                        {
                            if (bytes.Length + read > ReferenceDatasetService.MaximumResponseBytes)
                                throw new InvalidDataException("Reference response exceeds its size limit");
                            bytes.Write(buffer, 0, read);
                        }
                        return new ReferenceResponse(status, revision, Encoding.UTF8.GetString(bytes.ToArray()));
                    }
                }
            }
        }
    }
}
