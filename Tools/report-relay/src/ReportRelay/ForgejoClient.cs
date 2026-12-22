using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace ReportRelay;

/// <summary>
/// The three Forgejo calls the relay makes, all to the one configured
/// repository: list its labels, create an issue, attach a file to it. Nothing
/// from a report ever becomes part of an address, redirects are not followed
/// (so the token cannot be sent elsewhere), and errors are logged by status
/// code only.
/// </summary>
public sealed class ForgejoClient
{
    readonly HttpClient m_Http;
    readonly RelayOptions m_Options;
    readonly ILogger m_Log;
    readonly SemaphoreSlim m_LabelLock = new(1, 1);
    long[]? m_LabelIds;

    public ForgejoClient(RelayOptions options, HttpMessageHandler? handler, ILogger log)
    {
        m_Options = options;
        m_Log = log;
        handler ??= new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(10) };
        m_Http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = new Uri(options.ForgejoUrl.ToString().TrimEnd('/') + "/api/v1/"),
            Timeout = TimeSpan.FromSeconds(30),
        };
        m_Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", options.Token);
        m_Http.DefaultRequestHeaders.UserAgent.ParseAdd("OpenSquare-ReportRelay/1");
        m_Http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    string RepoPath => $"repos/{Uri.EscapeDataString(m_Options.Owner)}/{Uri.EscapeDataString(m_Options.Repo)}/";

    sealed class Label
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
    }

    sealed class CreatedIssue
    {
        [JsonPropertyName("number")] public long Number { get; set; }
    }

    sealed class NewIssue
    {
        [JsonPropertyName("title")] public required string Title { get; init; }
        [JsonPropertyName("body")] public required string Body { get; init; }
        [JsonPropertyName("labels")] public required long[] Labels { get; init; }
    }

    /// <summary>
    /// The configured labels' ids, looked up once (at start, and again on the
    /// next report if Forgejo could not be reached). A label that does not
    /// exist is left out with a warning, so reports still arrive.
    /// </summary>
    public async Task<long[]?> LabelIdsAsync(CancellationToken cancel)
    {
        if (m_LabelIds != null)
        {
            return m_LabelIds;
        }

        await m_LabelLock.WaitAsync(cancel);
        try
        {
            if (m_LabelIds != null)
            {
                return m_LabelIds;
            }

            var byName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            for (int page = 1; page <= 20; page++)
            {
                using HttpResponseMessage response = await m_Http.GetAsync(RepoPath + $"labels?page={page}&limit=50", cancel);
                if (!response.IsSuccessStatusCode)
                {
                    m_Log.LogWarning("Could not list the repository's labels: HTTP {Status}", (int)response.StatusCode);
                    return null;
                }

                List<Label>? labels = await response.Content.ReadFromJsonAsync<List<Label>>(cancel);
                if (labels == null || labels.Count == 0)
                {
                    break;
                }

                foreach (Label label in labels)
                {
                    if (label.Name != null)
                    {
                        byName.TryAdd(label.Name, label.Id);
                    }
                }
            }

            var ids = new List<long>();
            foreach (string name in m_Options.Labels)
            {
                if (byName.TryGetValue(name, out long id))
                {
                    ids.Add(id);
                }
                else
                {
                    m_Log.LogWarning("The repository has no label named {Label}; reports are filed without it", name);
                }
            }

            m_LabelIds = ids.ToArray();
            return m_LabelIds;
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is System.Text.Json.JsonException)
        {
            m_Log.LogWarning("Could not list the repository's labels: {Error}", e.GetType().Name);
            return null;
        }
        finally
        {
            m_LabelLock.Release();
        }
    }

    /// <summary>Creates the issue; its number, or null when Forgejo refused or could not be reached.</summary>
    public async Task<long?> CreateIssueAsync(string title, string body, long[] labels, CancellationToken cancel)
    {
        try
        {
            using HttpResponseMessage response = await m_Http.PostAsJsonAsync(RepoPath + "issues", new NewIssue { Title = title, Body = body, Labels = labels }, cancel);
            if (!response.IsSuccessStatusCode)
            {
                m_Log.LogError("Forgejo refused the issue: HTTP {Status}", (int)response.StatusCode);
                return null;
            }

            CreatedIssue? created = await response.Content.ReadFromJsonAsync<CreatedIssue>(cancel);
            return created?.Number;
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is System.Text.Json.JsonException)
        {
            m_Log.LogError("Could not reach Forgejo to file the issue: {Error}", e.GetType().Name);
            return null;
        }
    }

    /// <summary>Replaces the issue's body; false when it failed.</summary>
    public async Task<bool> UpdateBodyAsync(long issue, string body, CancellationToken cancel)
    {
        try
        {
            using HttpResponseMessage response = await m_Http.PatchAsJsonAsync(RepoPath + $"issues/{issue}", new { body }, cancel);
            if (!response.IsSuccessStatusCode)
            {
                m_Log.LogWarning("Forgejo refused to update issue {Issue}: HTTP {Status}", issue, (int)response.StatusCode);
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
        {
            m_Log.LogWarning("Could not update issue {Issue}: {Error}", issue, e.GetType().Name);
            return false;
        }
    }

    /// <summary>Attaches a file to the issue under a name the relay chose; false when it failed.</summary>
    public async Task<bool> AttachAsync(long issue, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancel)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ReadOnlyMemoryContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "attachment", fileName);
            using HttpResponseMessage response = await m_Http.PostAsync(RepoPath + $"issues/{issue}/assets?name={Uri.EscapeDataString(fileName)}", form, cancel);
            if (!response.IsSuccessStatusCode)
            {
                m_Log.LogWarning("Forgejo refused the attachment on issue {Issue}: HTTP {Status}", issue, (int)response.StatusCode);
                return false;
            }

            return true;
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
        {
            m_Log.LogWarning("Could not attach the file to issue {Issue}: {Error}", issue, e.GetType().Name);
            return false;
        }
    }
}
