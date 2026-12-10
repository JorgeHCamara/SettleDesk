using System.Text.Json;
using System.Text.RegularExpressions;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The observability configuration is provisioned from files. These tests read the files the
/// way an operator would: every required alert exists, every alert names a runbook that is in
/// the repository, every dashboard parses, and no image floats.
/// </summary>
public partial class ObservabilityConfigTests
{
    private static readonly string Root = FindRoot();

    private static readonly string[] RequiredAlerts =
    [
        "ingest-dlq-not-empty",
        "queue-oldest-message-age-high",
        "lambda-error-rate-high",
        "api-p95-latency-high",
        "api-5xx-rate-high",
        "idempotency-rejections-spike",
    ];

    private static readonly string[] Dashboards =
    [
        "ingest-pipeline.json",
        "api-and-edge.json",
        "database.json",
        "lambda-workers.json",
        "reconciliation.json",
    ];

    private static string RulesFile => File.ReadAllText(
        Path.Combine(Root, "obs", "grafana", "provisioning", "alerting", "rules.yml"));

    [Fact]
    public void Every_required_alert_rule_is_provisioned()
    {
        var titles = TitlePattern().Matches(RulesFile).Select(m => m.Groups[1].Value).ToList();

        titles.Should().Contain(RequiredAlerts);
        titles.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Every_alert_rule_links_to_a_runbook_that_exists_in_the_repository()
    {
        var rules = RulesFile;
        var titles = TitlePattern().Matches(rules).Count;
        var links = RunbookPattern().Matches(rules).Select(m => m.Groups[1].Value).ToList();

        links.Should().HaveCount(titles, "each rule has exactly one runbook_url annotation");
        foreach (var link in links)
        {
            File.Exists(Path.Combine(Root, link.Replace('/', Path.DirectorySeparatorChar)))
                .Should().BeTrue($"{link} is linked from an alert");
        }
    }

    [Fact]
    public void The_dead_letter_alert_waits_five_minutes_and_is_severity_high()
    {
        var rule = RulesFile.Split("- uid:").Single(block => block.Contains("title: ingest-dlq-not-empty", StringComparison.Ordinal));

        rule.Should().Contain("for: 5m");
        rule.Should().Contain("severity: high");
        rule.Should().Contain("params: [0]");
    }

    [Fact]
    public void Every_dashboard_is_valid_json_with_a_unique_uid_and_panels()
    {
        var directory = Path.Combine(Root, "obs", "grafana", "dashboards");
        Directory.GetFiles(directory, "*.json").Select(Path.GetFileName).Should().BeEquivalentTo(Dashboards);

        var uids = new List<string>();
        foreach (var file in Dashboards)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, file)));
            uids.Add(document.RootElement.GetProperty("uid").GetString()!);
            document.RootElement.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
            document.RootElement.GetProperty("panels").GetArrayLength().Should().BeGreaterThan(3, file);
        }

        uids.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void The_ingest_dashboard_can_show_the_logs_of_one_document()
    {
        var dashboard = File.ReadAllText(Path.Combine(Root, "obs", "grafana", "dashboards", "ingest-pipeline.json"));

        dashboard.Should().Contain("\"name\": \"documentId\"");
        dashboard.Should().Contain("documentId=\\\"$documentId\\\"");
    }

    [Fact]
    public void Every_compose_image_is_pinned()
    {
        var images = ImagePattern().Matches(File.ReadAllText(Path.Combine(Root, "docker-compose.yml")))
            .Select(m => m.Groups[1].Value).ToList();

        images.Should().NotBeEmpty();
        images.Should().OnlyContain(image => image.Contains(':', StringComparison.Ordinal)
            && !image.EndsWith(":latest", StringComparison.Ordinal));
        images.Should().Contain(image => image.StartsWith("prom/prometheus:v", StringComparison.Ordinal));
        images.Should().Contain(image => image.StartsWith("grafana/grafana:", StringComparison.Ordinal));
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SettleDesk.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("SettleDesk.slnx was not found above the test directory.");
    }

    [GeneratedRegex(@"^\s+title: (\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"runbook_url: https://github\.com/JorgeHCamara/SettleDesk/blob/main/(docs/runbooks/\S+\.md)")]
    private static partial Regex RunbookPattern();

    [GeneratedRegex(@"^\s+image: (\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex ImagePattern();
}
