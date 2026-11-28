using DicomDownloader.Models;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace DicomDownloader.Institutions;

public sealed partial class Zy91Client : InstitutionClient
{
    private const string BaseUrl = "https://yyx.zy91.com:5443";
    private const int ResultPerPage = int.MaxValue;

    [GeneratedRegex(@"serInfo(\d+).*?""modality"":""(.*?)"".*?""bodyPart"":""(.*?)"".*?""serNumber"":""(\d+)""",
        RegexOptions.Compiled)]
    private static partial Regex SeriesInfoPattern();

    [GeneratedRegex(@"serObj(\d+).*?""imageURL"":""(.*?)"".*?""imageNumber"":""(\d+)""",
        RegexOptions.Compiled)]
    private static partial Regex SeriesImagePattern();

    public override string Name => "浙江大学医学院附属第一医院";

    public override Uri LoginUrl { get; } = new("https://yyx.zy91.com:6443");

    private string? _phoneNum;

    public override Task InitializeWebViewAsync(WebView2 webView, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var core = webView.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");

        if (!AttachedWebViews.TryAdd(core, 0))
        {
            return Task.CompletedTask;
        }

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.XmlHttpRequest);
        core.WebResourceRequested += (_, e) => OnWebResourceRequested(e);

        _env = webView.CoreWebView2.Environment;

        return Task.CompletedTask;
    }

    private CoreWebView2Environment? _env;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CoreWebView2, object>
        AttachedWebViews = [];

    private void OnWebResourceRequested(CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri)
            || !uri.AbsolutePath.Contains("/StudyReports", StringComparison.OrdinalIgnoreCase)
            || !e.Request.Method.Equals("GET", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var phone = HttpUtility.ParseQueryString(uri.Query)["phoneNum"];

        var authorization = e.Request.Headers.GetHeader("Authorization");

        if (_env is not null)
        {
            e.Response = _env.CreateWebResourceResponse(
                null, 204, "No Content", "Access-Control-Allow-Origin: *");
        }

        if (!string.IsNullOrWhiteSpace(authorization) || !string.IsNullOrWhiteSpace(phone))
        {
            _phoneNum = phone;
            Http.DefaultRequestHeaders.Add("Authorization", authorization);
            RaiseLoginCompleted();
        }
    }

    public override async Task<IReadOnlyList<StudyEntry>> GetStudiesAsync(
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_phoneNum))
        {
            throw new InvalidOperationException("缺少手机号");
        }

        var list = new List<StudyEntry>();
        var page = 1;
        var seq = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var url = $"{BaseUrl}//api/User/StudyReports" +
                $"?page={page}&resultPerPage={ResultPerPage}&phoneNum={_phoneNum}";

            using var resp = await Http.GetAsync(url, ct);
            resp.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            if (!root.TryGetProperty("success", out var success) || success.GetBoolean() != true)
            {
                var msg = root.TryGetProperty("message", out var m)
                    ? m.GetString() : root.TryGetProperty("msg", out var msgEl)
                        ? msgEl.GetString() : null;
                throw new InvalidOperationException(
                    $"拉取报告列表失败：{msg ?? $"HTTP {resp.StatusCode}"}");
            }

            var data = root.GetProperty("data");
            if (data.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            foreach (var item in data.EnumerateArray())
            {
                var accession = GetString(item, "SID");
                var patientName = GetString(item, "PatientsName");
                var alias = GetString(item, "StudiesExamineAlias");
                var date = ParseDate(GetString(item, "StudiesDoneDateTime"));
                var resultsIndex = GetString(item, "ResultsIndex");
                var hospitalId = GetString(item, "Hospital");
                var conclusion = GetString(item, "ReportsConclusion");

                var stamp = date?.ToString("yyyyMMddHHmmss") ?? string.Empty;
                var id = $"zy91-{++seq}";

                ReportLookup[id] = (
                    SID: accession,
                    ResultsIndex: resultsIndex,
                    HospitalId: hospitalId,
                    Conclusion: conclusion);

                list.Add(new StudyEntry
                {
                    Id = id,
                    StudyName = $"{patientName}-{alias}-{stamp}",
                    PatientName = patientName,
                    StudyAlias = alias,
                    StudyDateTime = date,
                });
            }

            if (data.GetArrayLength() < ResultPerPage)
            {
                break;
            }
            page++;
        }

        return list;
    }

    public override async Task<IReadOnlyList<ImageDownloadItem>> GetImagesAsync(
        StudyEntry study, CancellationToken ct = default)
    {
        var html = await FetchDetailHtmlAsync(study, ct);

        var serInfoMap = new Dictionary<string, string>();
        foreach (Match m in SeriesInfoPattern().Matches(html))
        {
            var modality = m.Groups[2].Value;
            var bodyPart = m.Groups[3].Value;
            var serNumber = m.Groups[4].Value;

            var name = $"[{serNumber}] {modality}";
            if (!string.IsNullOrEmpty(bodyPart))
            {
                name += " " + bodyPart;
            }
            serInfoMap[m.Groups[1].Value] = name;
        }

        var items = new List<ImageDownloadItem>();
        foreach (Match m in SeriesImagePattern().Matches(html))
        {
            var serObjId = m.Groups[1].Value;
            var imageUrl = m.Groups[2].Value;
            var imageNumber = int.Parse(m.Groups[3].Value);
            if (!serInfoMap.TryGetValue(serObjId, out string? seriesName))
            {
                throw new InvalidOperationException($"不存在该系列：{serObjId}");
            }
            var url = imageUrl.Replace("http://localhost:1000/", BaseUrl + "/");
            items.Add(new ImageDownloadItem { RelativePath = Path.Combine(study.StudyName, seriesName, $"{imageNumber:000}.dcm"), Url = new Uri(url) });
        }

        return items;
    }

    private async Task<string> FetchDetailHtmlAsync(StudyEntry study, CancellationToken ct)
    {
        if (!ReportLookup.TryGetValue(study.Id, out var report))
        {
            throw new InvalidOperationException("未找到该检查的机构内部数据，请重新加载检查列表");
        }

        var url = $"{BaseUrl}//Api/User/StudyReport" +
            $"?accessionNumber={Uri.EscapeDataString(report.SID)}" +
            $"&resultsIndex={Uri.EscapeDataString(report.ResultsIndex)}" +
            $"&hospitalId={Uri.EscapeDataString(report.HospitalId)}";

        using var resp = await Http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var data = doc.RootElement.GetProperty("data");
        var viewerUrl = data.TryGetProperty("ViewerUrl", out var v) ? v.GetString() : null;
        if (string.IsNullOrEmpty(viewerUrl))
        {
            throw new InvalidOperationException("详情页地址为空");
        }

        return await Http.GetStringAsync(viewerUrl, ct);
    }

    private readonly Dictionary<string, (string SID, string ResultsIndex, string HospitalId, string Conclusion)> ReportLookup = [];

    public override Task AfterDownloadAsync(StudyEntry study, string rootDir,
        CancellationToken ct = default)
    {
        if (!ReportLookup.TryGetValue(study.Id, out var report))
        {
            return Task.CompletedTask;
        }

        var dir = Path.Combine(rootDir, study.StudyName);
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, "conclusion.txt"),
            report.Conclusion.Trim() + "\n",
            System.Text.Encoding.UTF8);

        return Task.CompletedTask;
    }

    private static string GetString(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v))
            return string.Empty;

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString() ?? string.Empty,
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => v.GetRawText()
        };
    }

    private static DateTimeOffset? ParseDate(string? text)
            => DateTimeOffset.TryParse(text, out var d) ? d : null;
}
