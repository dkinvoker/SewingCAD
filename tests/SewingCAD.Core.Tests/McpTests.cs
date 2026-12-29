using System.IO.Pipelines;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Mcp;

namespace SewingCAD.Core.Tests;

/// <summary>The server sets the language of core messages for the time of a call, so nothing else may run beside it.</summary>
[CollectionDefinition(nameof(McpCollection), DisableParallelization = true)]
public sealed class McpCollection;

/// <summary>Talks to the real server through the protocol, the way an agent does.</summary>
[Collection(nameof(McpCollection))]
public sealed class McpTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sewingcad-mcp").FullName;
    private readonly CancellationTokenSource _stop = new();
    private readonly McpSession _session = new();
    private ServiceProvider _services = null!;
    private McpClient _client = null!;
    private Task _server = null!;

    private string File1 => Path.Combine(_dir, "p.swcad");

    public async ValueTask InitializeAsync()
    {
        Pipe toServer = new(), toClient = new();
        var services = new ServiceCollection();
        services.AddLogging();
        McpHost.AddServer(services, _session).WithStreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream());
        _services = services.BuildServiceProvider();
        _server = _services.GetRequiredService<McpServer>().RunAsync(_stop.Token);
        _client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _stop.CancelAsync();
        try
        {
            await _server;
        }
        catch (OperationCanceledException)
        {
        }
        await _services.DisposeAsync();
        Directory.Delete(_dir, true);
    }

    private async Task<(string Text, string? Note)> Raw(string tool, object? args = null)
    {
        var map = args == null ? null : JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(args))!.AsObject().ToDictionary(kv => kv.Key, kv => (object?)kv.Value);
        var result = await _client.CallToolAsync(tool, map, cancellationToken: TestContext.Current.CancellationToken);
        var texts = result.Content.OfType<TextContentBlock>().Select(c => c.Text).ToList();
        return (texts[0], texts.ElementAtOrDefault(1));
    }

    private async Task<JsonNode> Ok(string tool, object? args = null)
    {
        var node = JsonNode.Parse((await Raw(tool, args)).Text)!;
        Assert.True(node["ok"]?.GetValue<bool>() ?? true, $"{tool}: {node["error"]}");
        return node;
    }

    private async Task<string> Fails(string tool, object? args = null)
    {
        var node = JsonNode.Parse((await Raw(tool, args)).Text)!;
        Assert.False(node["ok"]!.GetValue<bool>(), $"{tool} was accepted");
        return node["error"]!.GetValue<string>();
    }

    private Task<JsonNode> New(string language = "en", string audience = "men") => Ok("new_project", new { path = File1, name = "Test", language, audience });

    private async Task AddRectangles(params string[] ids)
    {
        foreach (var id in ids) await Ok("add_rectangle_piece", new { name = id, id, width = "30", height = "40" });
    }

    // ---------------------------------------------------------------- errors and input

    [Fact]
    public async Task ErrorsSayWhatIsWrong()
    {
        Assert.Contains("No project is open", await Fails("get_project"));
        Assert.Contains("No project is open", await Fails("evaluate"));
        await New();
        Assert.Contains("name", await Fails("set_variable", new { formula = "3" }));
        Assert.Contains("Unknown argument 'colour' – did you mean 'color'?", await Fails("add_material", new { name = "x", fabric = "wool", colour = "#FFFFFF" }));
        Assert.Contains("'x' must be of type string, not number", await Fails("set_point", new { piece = "a", name = "A", x = 5, y = "1" }));
        await AddRectangles("front");
        Assert.Contains("did you mean 'front'?", await Fails("get_piece", new { piece = "frnt" }));
        Assert.Contains("mens-shirt", await Fails("open_sample", new { id = "shirt" }));
        await Fails("open_project", new { path = Path.Combine(_dir, "missing.swcad") });
    }

    public static TheoryData<string, string, string> WrongInput() => new()
    {
        { "add_accessory", """{"type":"button","piece":"a","x":"1","y":"1","finish":"gold"}""", "pearl" },
        { "add_accessory", """{"type":"zipper","piece":"a","x":"1","y":"1"}""", "x2" },
        { "add_accessory", """{"type":"button","piece":"a","x":"1","y":"1","count":5}""", "x2" },
        { "add_step_figure", """{"index":0,"kind":"section","sectionType":"nope"}""", "hem-double" },
        { "add_step_figure", """{"index":0,"kind":"machine","stitch":"nope"}""", "zigzag" },
        { "add_step_figure", """{"index":0,"kind":"cutting","materialId":"nope"}""", "nope" },
        { "add_embroidery_stroke", """{"piece":"a","points":[0,0,1,1],"color":"#FFFFFF","stitch":"nope"}""", "satin" },
        { "render_preview", """{"path":"x.png","view":"side"}""", "pattern" },
        { "render_preview", """{"path":"x.png","step":99}""", "99" },
        { "export_pdf", """{"path":"x.pdf","paper":"A5"}""", "Letter" },
        { "export_pdf", """{"path":"x.pdf","language":"de"}""", "pl" },
        { "export_svg", """{"path":"p.swcad"}""", ".swcad" },
        { "update_material", """{"id":"main","pattern":"plaid"}""", "checks" },
        { "update_material", """{"id":"main","patternColor":"red"}""", "#RRGGBB" },
        { "update_material", """{"id":"main","width":-5}""", "width" },
        { "set_measurement", """{"name":"chest","value":-10}""", "chest" },
        { "set_profile", """{"name":"M","values":{"waist":0}}""", "waist" },
        { "evaluate", """{"measurements":{"chst":90}}""", "chest" },
        { "set_edge", """{"piece":"a","index":0,"kind":"7"}""", "Quadratic" },
        { "set_edge", """{"piece":"a","index":0,"kind":"Cubic"}""", "control1" },
        { "set_edge", """{"piece":"a","index":0,"control1":"A"}""", "Quadratic" },
        { "set_piece_properties", """{"piece":"a","cutCount":0}""", "cutCount" },
        { "set_piece_properties", """{"piece":"a","region":"arm"}""", "sleeve-left" },
        { "set_project_info", """{"difficulty":9}""", "5" },
        { "set_project_info", """{"audience":"dogs"}""", "kids" },
        { "update_instruction_step", """{"index":7,"title":"x"}""", "0..0" },
        { "add_seam", """{"pieceA":"a","edgeA":0,"pieceB":"b","edgeB":0,"topstitchRows":9}""", "topstitchRows" },
        { "insert_block", """{"blockId":"cape"}""", "bodice-front" },
    };

    [Theory]
    [MemberData(nameof(WrongInput))]
    public async Task WrongInputIsRefusedAndChangesNothing(string tool, string args, string mentions)
    {
        await New();
        await AddRectangles("a", "b");
        await Ok("add_instruction_step", new { title = "Step", body = "" });
        var before = await File.ReadAllTextAsync(File1, TestContext.Current.CancellationToken);
        Assert.Contains(mentions, await Fails(tool, JsonNode.Parse(args)));
        Assert.Equal(before, await File.ReadAllTextAsync(File1, TestContext.Current.CancellationToken));
        Assert.Equal(before, ProjectSerializer.Serialize(_session.Project!));
    }

    [Fact]
    public async Task BrokenNotionPositionIsAProblem()
    {
        await New();
        await AddRectangles("a");
        var r = await Ok("add_accessory", new { type = "button", piece = "a", x = "foo", y = "1" });
        Assert.Contains("foo", r["problems"]!.ToJsonString());
        r = await Ok("update_accessory", new { id = r["result"]!["id"]!.GetValue<string>(), x = "2", size = 2 });
        Assert.Null(r["problems"]);
        Assert.Equal(("2", 2.0), (_session.Project!.Accessories[0].X, _session.Project.Accessories[0].Size));
    }

    // ---------------------------------------------------------------- files

    [Fact]
    public async Task ExistingFilesAreReplacedOnlyOnRequest()
    {
        await New();
        await Ok("set_project_info", new { summary = "precious" });
        Assert.Contains("overwrite", await Fails("new_project", new { path = File1, name = "Other" }));
        Assert.Contains("overwrite", await Fails("open_sample", new { id = "mens-tshirt", savePath = File1 }));
        Assert.Equal("precious", ProjectSerializer.Load(File1).Summary);
        Assert.Equal("precious", _session.Project!.Summary);
        await Ok("new_project", new { path = File1, name = "Other", overwrite = true });
        Assert.Equal("Other", ProjectSerializer.Load(File1).Name);
    }

    [Fact]
    public async Task AFileChangedOutsideIsReloadedBeforeTheNextCall()
    {
        await New();
        var p = ProjectSerializer.Load(File1);
        p.Summary = "typed by the user";
        ProjectSerializer.Save(p, File1);
        var (_, note) = await Raw("set_variable", new { name = "ease", formula = "3" });
        Assert.Contains("reloaded", note);
        var saved = ProjectSerializer.Load(File1);
        Assert.Equal("typed by the user", saved.Summary);
        Assert.Contains(saved.Variables, v => v.Name == "ease");
        Assert.Null((await Raw("get_project")).Note);
    }

    [Fact]
    public async Task UnsavedEditsAndAnOutsideChangeAreAConflict()
    {
        await New();
        await Ok("set_autosave", new { enabled = false });
        await Ok("set_variable", new { name = "ease", formula = "3" });
        var p = ProjectSerializer.Load(File1);
        p.Summary = "typed by the user";
        ProjectSerializer.Save(p, File1);
        Assert.Contains("unsaved", (await Raw("set_autosave", new { enabled = true })).Note);
        Assert.False((await Ok("set_variable", new { name = "ease", formula = "4" }))["saved"]!.GetValue<bool>());
        await Fails("save_project");
        Assert.Equal("typed by the user", ProjectSerializer.Load(File1).Summary);
        await Ok("save_project", new { overwrite = true });
        Assert.Equal("4", ProjectSerializer.Load(File1).Variables.Single().Formula);
    }

    [Theory]
    [InlineData("""{"pieces":null,"seams":null,"accessories":null}""")]
    [InlineData("""{"pieces":[null]}""")]
    [InlineData("{ not json")]
    public async Task DamagedJsonNeverReachesTheFile(string json)
    {
        await New();
        await AddRectangles("a");
        // repaired or refused, but the session and the file stay usable
        await Raw("replace_project_json", new { json });
        await Ok("get_project", new { detail = "full" });
        Assert.NotNull(McpSession.Load(File1));
        await Ok("set_variable", new { name = "ease", formula = "3" });
    }

    // ---------------------------------------------------------------- seams

    [Fact]
    public async Task SeamsCanBeCorrected()
    {
        await New();
        await AddRectangles("a", "b", "c");
        var id = (await Ok("add_seam", new { pieceA = "a", edgeA = 0, pieceB = "b", edgeB = 1, name = "side" }))["result"]!["id"]!.GetValue<string>();
        Assert.False(ProjectEvaluator.Evaluate(_session.Project!) is var ev && SeamCheck.Measure(ev, _session.Project!.Seams[0]).Ok);
        var r = await Ok("update_seam", new { id, b = new[] { "b:0" }, topstitchRows = 2, ease = "0.2" });
        Assert.True(r["result"]!["fits"]!.GetValue<bool>());
        var seam = Assert.Single(_session.Project!.Seams);
        Assert.Equal((0, 2, "0.2"), (seam.EdgeB, seam.TopstitchRows, seam.Ease));
        // one edge, one seam
        Assert.Contains("side", await Fails("add_seam", new { pieceA = "c", edgeA = 0, pieceB = "b", edgeB = 0 }));
        Assert.Contains("side", await Fails("add_seam", new { pieceA = "a", edgeA = 0, pieceB = "b", edgeB = 0 }));
        await Ok("remove_seam", new { id = "side" });
        await Ok("add_seam", new { pieceA = "c", edgeA = 0, pieceB = "b", edgeB = 0 });
    }

    [Fact]
    public void ADuplicateSeamIsReportedAndDoesNotBreakTheDrape()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        foreach (var seam in p.Seams.ToList())
        {
            var twin = ProjectSerializer.CloneObject(seam);
            twin.Id += "x";
            p.Seams.Add(twin);
        }
        Assert.Contains(PatternCheck.Run(p), i => i.Kind == IssueKind.SeamEdge);
        Assert.NotEmpty(Rendering.GarmentRenderer.RenderPng(p, 100, 120, 0));
    }

    [Fact]
    public async Task PiecesWithoutSeamsAreReported()
    {
        await New();
        foreach (var blockId in new[] { "bodice-front", "bodice-back" }) await Ok("insert_block", new { blockId });
        Assert.Contains("Unsewn", (await Raw("check_pattern")).Text);
        await Ok("add_seam", new { pieceA = "bodicefront", edgeA = 1, pieceB = "bodiceback", edgeB = 1 });
        Assert.DoesNotContain("Unsewn", (await Raw("check_pattern")).Text);
    }

    // ---------------------------------------------------------------- undo and batch

    [Fact]
    public async Task UndoAndBatch()
    {
        await New();
        var empty = ProjectSerializer.Serialize(_session.Project!);
        var error = await Fails("batch", new { calls = new object[]
        {
            new { tool = "set_variable", args = new { name = "w", formula = "20" } },
            new { tool = "set_point", args = new { piece = "nope", name = "A", x = "0", y = "0" } },
        } });
        Assert.Contains("Call 1 (set_point)", error);
        Assert.Equal(empty, await File.ReadAllTextAsync(File1, TestContext.Current.CancellationToken));
        Assert.Contains("not an editing tool", await Fails("batch", new { calls = new object[] { new { tool = "export_pdf", args = new { path = "x.pdf" } } } }));
        Assert.Contains("'formula' is missing", await Fails("batch", new { calls = new object[] { new { tool = "set_variable", args = new { name = "w" } } } }));

        var r = await Ok("batch", new { calls = new object[]
        {
            new { tool = "set_variable", args = new { name = "w", formula = "20" } },
            new { tool = "add_rectangle_piece", args = new { name = "Band", id = "band", width = "w", height = "5" } },
            new { tool = "set_edge", args = new { piece = "band", index = 0, seamAllowance = "2" } },
        } });
        Assert.Equal("band", r["result"]![1]!["id"]!.GetValue<string>());
        Assert.Equal("2", ProjectSerializer.Load(File1).Pieces[0].Outline[0].SeamAllowance);
        await Ok("set_variable", new { name = "w", formula = "30" });
        Assert.Equal(1, (await Ok("undo"))["stepsLeft"]!.GetValue<int>());
        Assert.Equal("20", ProjectSerializer.Load(File1).Variables[0].Formula);
        await Ok("undo");
        Assert.Equal(empty, await File.ReadAllTextAsync(File1, TestContext.Current.CancellationToken));
        await Fails("undo");
    }

    // ---------------------------------------------------------------- language, blocks, overview

    [Fact]
    public async Task APolishProjectIsPolishThroughout()
    {
        await New("pl", "women");
        var r = (await Raw("insert_block", new { blockId = "skirt" })).Text;
        Assert.Contains("Przód spódnicy", r); // readable, not \u escapes
        Assert.Contains("talia", r);
        Assert.Contains("biodra", _session.Project!.Pieces[0].Points.First(x => x.Name == "H").X);
        Assert.Contains("'talia'", await Fails("set_measurement", new { name = "waist", value = 70 }));
        Assert.Contains("talia", (await Ok("set_variable", new { name = "x", formula = "waist/2" }))["problems"]!.ToJsonString());
        // the messages of the core library are back in the caller's language afterwards
        Assert.Equal("en", Localization.CoreText.Language);
    }

    [Theory]
    [InlineData("women", 41)]
    [InlineData("men", 45)]
    public async Task SkirtAndTrouserBlocksHangFromTheWaist(string audience, double waist)
    {
        await New("en", audience);
        foreach (var blockId in new[] { "skirt", "skirt-back", "trouser-front", "trouser-back" }) await Ok("insert_block", new { blockId });
        Assert.All(_session.Project!.Pieces, p => Assert.Equal(waist, p.Placement.Top));
        Assert.Equal("back", _session.Project!.Pieces[1].Placement.Region);
        await Ok("add_seam", new { pieceA = "skirt", edgeA = 1, pieceB = "skirtback", edgeB = 1, moreA = new[] { "skirt:2" }, moreB = new[] { "skirtback:2" } });
        var ev = ProjectEvaluator.Evaluate(_session.Project!);
        Assert.True(SeamCheck.Measure(ev, _session.Project!.Seams[0]).Ok);
        Assert.Equal(0, Assert.Single(Darts.Find(ev.Pieces[1])).Edge);
    }

    [Fact]
    public async Task FitReportAndFacingAreTools()
    {
        await New("en", "women");
        var skirt = await Ok("insert_block", new { blockId = "circle-skirt-half" });
        Assert.Contains("circleskirtback", skirt.ToJsonString());
        var report = await Ok("get_fit_report");
        Assert.False(report["fits"]!.GetValue<bool>());
        var rows = report["sizes"]![0]!["rows"]!.AsArray();
        Assert.Contains(rows, r => r!["point"]!.GetValue<string>() == "Waist" && r["ease"]!.GetValue<double>() == 1);
        Assert.Contains(rows, r => r!["verdict"]!.GetValue<string>() == "TooSmall");
        await Ok("add_accessory", new { type = "zipper", piece = "circleskirt", x = "WS.x", y = "WS.y", x2 = "WS.x + 14", y2 = "WS.y + 14" });
        Assert.DoesNotContain("TooSmall", (await Ok("get_fit_report")).ToJsonString());
        Assert.Contains("facing", (await Ok("add_facing", new { piece = "circleskirt", edges = new[] { 0 }, width = "4" })).ToJsonString());
        Assert.Contains("wider", await Fails("add_facing", new { piece = "circleskirt", edges = new[] { 0 }, width = "80" }));
    }

    [Fact]
    public async Task TheOverviewIsShortAndTheRestIsAvailable()
    {
        await Ok("open_sample", new { id = "mens-shirt" });
        var summary = (await Raw("get_project")).Text;
        Assert.True(summary.Length < 9000, $"{summary.Length} characters");
        Assert.DoesNotContain("\\u", summary);
        Assert.DoesNotMatch(new Regex("\"[A-Z][A-Za-z]*\":"), summary);
        Assert.True((await Raw("get_project", new { detail = "full" })).Text.Length > summary.Length * 2);
        var piece = await Ok("get_piece", new { piece = "front" });
        Assert.NotEmpty(piece["points"]!.AsArray());
        Assert.NotEmpty(piece["seams"]!.AsArray());
        // a round trip through the JSON tools keeps the project
        var before = ProjectSerializer.Serialize(_session.Project!);
        await Ok("replace_project_json", new { json = (await Raw("get_project_json")).Text });
        Assert.Equal(before, ProjectSerializer.Serialize(_session.Project!));
    }

    [Fact]
    public async Task SavedPeopleAreListedWithoutValuesAndAppliedToTheProject()
    {
        _session.PeopleFile = Path.Combine(_dir, "people.json");
        await Ok("new_project", new { path = File1, name = "Test", language = "pl" });
        Assert.Contains("My measurements", await Fails("apply_person", new { name = "Ania" }));
        var library = SewingCAD.Core.IO.PeopleLibrary.Load(_session.PeopleFile);
        library.People.Add(new SewingCAD.Core.IO.Person { Name = "Ania", Values = { ["waist"] = 68.25 } });
        library.Save();
        var listed = (await Raw("list_people")).Text;
        Assert.Contains("\"waist\"", listed);
        Assert.DoesNotContain("68", listed);
        Assert.DoesNotContain("Ania", File.ReadAllText(File1));
        var applied = await Ok("apply_person", new { name = "ania" });
        Assert.Equal("talia", applied["result"]!["applied"]![0]!.GetValue<string>());
        Assert.Contains("68.25", File.ReadAllText(File1));
        Assert.Contains("Ania", await Fails("apply_person", new { name = "Ola" }));
    }

    [Fact]
    public async Task DocumentationMatchesTheTools()
    {
        var tools = (await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken)).Select(t => t.Name).ToHashSet();
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "SewingCAD.slnx"))) root = Path.GetDirectoryName(root)!;
        var readme = await File.ReadAllTextAsync(Path.Combine(root, "README.md"), TestContext.Current.CancellationToken);
        Assert.Contains($"through {tools.Count} tools", readme);
        var texts = Guide.Text + Guide.Short + await File.ReadAllTextAsync(Path.Combine(root, "docs", "agent-skill.md"), TestContext.Current.CancellationToken);
        var mentioned = Regex.Matches(texts, @"\b(?:get|list|open|new|save|set|add|remove|update|insert|export|render|check|transfer|curve|split|apply)_[a-z_]+\b").Select(m => m.Value).ToHashSet();
        Assert.Empty(mentioned.Except(tools));
        Assert.Contains("chest=klatka", Guide.Text);
    }
}
