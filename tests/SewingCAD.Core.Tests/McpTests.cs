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

    [Fact]
    public async Task EarlierVersionsAndThePhotoUnderTheDrawing()
    {
        _session.History = new VersionHistory(Path.Combine(_dir, "history"));
        await New();
        ProjectSerializer.Save(new Project { Name = "By hand" }, File1);
        await Ok("open_project", new { path = File1 });
        Assert.Contains("no earlier versions", await Fails("restore_version", new { index = 0 }));
        await Ok("set_project_info", new { name = "By agent" });
        await Ok("set_project_info", new { name = "By agent again" });
        Assert.Single(JsonNode.Parse((await Raw("list_versions")).Text)!.AsArray());
        await Ok("restore_version", new { index = 0 });
        Assert.Equal("By hand", ProjectSerializer.Load(File1).Name);
        await Ok("undo");
        Assert.Equal("By agent again", ProjectSerializer.Load(File1).Name);

        var photo = Path.Combine(_dir, "photo.png");
        File.WriteAllBytes(photo, new SewingCAD.Core.Rendering.RasterImage(200, 100).ToPng());
        Assert.Contains("pass path", await Fails("set_underlay", new { opacity = 0.5 }));
        await Ok("set_underlay", new { path = photo, pointA = new[] { 0, 0 }, pointB = new[] { 100, 0 }, distance = 10, x = 20, y = 30, locked = true });
        var underlay = (await Ok("get_project"))["underlay"]!;
        Assert.Equal("20 x 10 cm", underlay["size"]!.GetValue<string>());
        Assert.Contains("locked", await Fails("set_underlay", new { rotation = 5 }));
        Assert.Equal((20.0, 30.0), (_session.Project!.Underlay!.X, _session.Project.Underlay.Y));
        await Ok("remove_underlay");
        Assert.Empty(_session.Project.Images);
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
        Assert.Contains("'x' must be of type string, not boolean", await Fails("set_point", new { piece = "a", name = "A", x = true, y = "1" }));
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
        { "set_piece_properties", """{"piece":"a","top":5000}""", "300" },
        { "set_piece_properties", """{"piece":"a","offset":-301}""", "offset" },
        { "batch", """{"calls":[null]}""", "calls[0] is null" },
        { "set_points", """{"piece":"a","points":[{"name":"X","x":"1","y":"1"},null]}""", "points[1] is null" },
        { "batch", """{"calls":[{"tool":"set_points","args":{"piece":"a","points":[null]}}]}""", "points[0] is null" },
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

    [Fact]
    public async Task AnswersSayWhyNothingWasSaved()
    {
        await New();
        Assert.Null((await Ok("set_variable", new { name = "ease", formula = "3" }))["notSaved"]);
        Assert.Null((await Ok("get_project"))["notSaved"]);
        await Ok("set_autosave", new { enabled = false });
        Assert.Contains("Autosave is off", (await Ok("set_variable", new { name = "ease", formula = "4" }))["notSaved"]!.GetValue<string>());
        Assert.Contains("Autosave is off", (await Ok("get_project"))["notSaved"]!.GetValue<string>());
        // turning it on writes what is pending
        Assert.Null((await Ok("set_autosave", new { enabled = true }))["notSaved"]);
        Assert.Equal("4", ProjectSerializer.Load(File1).Variables.Single().Formula);

        await Ok("set_autosave", new { enabled = false });
        await Ok("set_variable", new { name = "ease", formula = "5" });
        var p = ProjectSerializer.Load(File1);
        p.Summary = "typed by the user";
        ProjectSerializer.Save(p, File1);
        foreach (var call in new[] { ("set_autosave", (object?)new { enabled = true }), ("set_variable", new { name = "ease", formula = "6" }), ("undo", null), ("get_project", null) })
            Assert.Contains("overwrite=true", (await Ok(call.Item1, call.Item2))["notSaved"]!.GetValue<string>());
        Assert.Equal("typed by the user", ProjectSerializer.Load(File1).Summary);

        await Ok("open_sample", new { id = "tote-bag" });
        Assert.Contains("no file yet", (await Ok("set_variable", new { name = "ease", formula = "3" }))["notSaved"]!.GetValue<string>());
    }

    [Fact]
    public async Task SamplesOpenInEnglishUnlessPolishIsAsked()
    {
        Assert.Equal("en", (await Ok("open_sample", new { id = "mens-shirt" }))["language"]!.GetValue<string>());
        Assert.Equal("pl", (await Ok("open_sample", new { id = "mens-shirt", language = "pl" }))["language"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData(null)]
    public async Task ABadFileAtStartIsReportedByTheFirstCall(string? content)
    {
        if (content != null) await File.WriteAllTextAsync(File1, content, TestContext.Current.CancellationToken);
        _session.OpenAtStart(File1);
        var (text, note) = await Raw("list_blocks");
        Assert.Contains("bodice", text);
        Assert.Contains(File1, note);
        Assert.Null((await Raw("list_blocks")).Note);
        await Ok("new_project", new { path = File1, name = "Test", overwrite = true });
    }

    [Fact]
    public async Task NumbersAreFormulasToo()
    {
        await New();
        await Ok("add_rectangle_piece", new { name = "a", id = "a", width = 30, height = 40.5 });
        await Ok("set_points", new { piece = "a", points = new object[] { new { name = "X", x = 0.00001, y = "B.x" } } });
        await Ok("batch", new { calls = new object[]
        {
            new { tool = "set_points", args = new { piece = "a", points = new object[] { new { name = "Y", x = 1.5, y = -2 } } } },
            new { tool = "set_piece_properties", args = new { piece = "a", seamAllowance = 2 } },
        } });
        var piece = Assert.Single(_session.Project!.Pieces);
        Assert.Equal(("30", "40.5", "2"), (piece.FindPoint("B")!.X, piece.FindPoint("C")!.Y, piece.SeamAllowance));
        Assert.Equal(("0.00001", "1.5", "-2"), (piece.FindPoint("X")!.X, piece.FindPoint("Y")!.X, piece.FindPoint("Y")!.Y));
    }

    [Fact]
    public async Task ACommaReadAsASeparatorIsPointedOut()
    {
        await New();
        await AddRectangles("a");
        Assert.Contains("2.5", (await Ok("evaluate_formula", new { formula = "max(2,5)" }))["warnings"]![0]!.GetValue<string>());
        Assert.Null((await Ok("evaluate_formula", new { formula = "max(2,5; 3)" }))["warnings"]);
        Assert.Single((await Ok("set_variable", new { name = "w", formula = "max(2,5)" }))["warnings"]!.AsArray());
        Assert.Single((await Ok("set_edge", new { piece = "a", index = 0, seamAllowance = "min(1,5)" }))["warnings"]!.AsArray());
        // only what this call has changed
        Assert.Null((await Ok("set_variable", new { name = "v", formula = "2,5" }))["warnings"]);
    }

    [Fact]
    public async Task RenamingAPieceKeepsFormulasThatNameIt()
    {
        await New();
        await Ok("add_rectangle_piece", new { name = "Front Part", id = "f", width = "30", height = "40" });
        await Ok("add_rectangle_piece", new { name = "back", id = "back", width = "FrontPart.B.x + FrontPart.A.len", height = "f.C.y" });
        var r = await Ok("set_piece_properties", new { piece = "f", name = "Left Front" });
        Assert.Null(r["problems"]);
        Assert.Equal("LeftFront.B.x + LeftFront.A.len", _session.Project!.Pieces[1].FindPoint("B")!.X);
        Assert.Equal("f.C.y", _session.Project!.Pieces[1].FindPoint("C")!.Y);
        // a name that no formula can hold
        await Ok("set_piece_properties", new { piece = "f", name = "Front (left)" });
        Assert.Equal("f.B.x + f.A.len", _session.Project!.Pieces[1].FindPoint("B")!.X);
    }

    [Fact]
    public async Task PiecesAreCopiedAndTurned()
    {
        await New();
        await Ok("add_rectangle_piece", new { name = "Front", id = "f", width = "chest/4", height = "40" });
        await Ok("add_accessory", new { type = "button", piece = "f", x = "B.x - 2", y = "5" });
        var id = (await Ok("duplicate_piece", new { piece = "f", newName = "Copy" }))["result"]!["id"]!.GetValue<string>();
        Assert.Equal(["f", id], _session.Project!.Accessories.Select(a => a.PieceId));

        var before = ProjectEvaluator.Evaluate(_session.Project!).Piece(id)!.Bounds;
        Assert.Null((await Ok("turn_piece", new { piece = id, turn = "rotate-right" }))["problems"]);
        var after = ProjectEvaluator.Evaluate(_session.Project!).Piece(id)!.Bounds;
        Assert.Equal((before.Width, before.Height), (after.Height, after.Width));
        Assert.Contains(_session.Project!.FindPiece(id)!.Points, p => p.Y.Contains("chest")); // still a formula
        Assert.Contains("rotate-left", await Fails("turn_piece", new { piece = id, turn = "over" }));
    }

    [Fact]
    public async Task ExportTurnsThePaperTheBetterWay()
    {
        await Ok("open_sample", new { id = "mens-jeans" });
        var r = await Ok("export_pdf", new { path = Path.Combine(_dir, "a.pdf") });
        var (portrait, landscape) = (r["sheets"]!["portrait"]!.GetValue<int>(), r["sheets"]!["landscape"]!.GetValue<int>());
        Assert.NotEqual(portrait, landscape);
        Assert.Equal(landscape < portrait, r["landscape"]!.GetValue<bool>());
        Assert.True((await Ok("export_pdf", new { path = Path.Combine(_dir, "b.pdf"), landscape = true }))["landscape"]!.GetValue<bool>());
    }

    [Fact]
    public async Task InstructionsAreDraftedFromTheSeams()
    {
        await Ok("open_sample", new { id = "mens-tshirt" });
        await Fails("draft_instructions", new { });
        await Ok("draft_instructions", new { complete = true, language = "en" });
        var drafted = (await Ok("draft_instructions", new { replace = true, language = "en" }))["result"]!;
        Assert.Equal("Cutting", drafted["added"]![0]!["title"]!.GetValue<string>());
        Assert.Equal(_session.Project!.Instructions.Count, drafted["added"]!.AsArray().Count);
        var again = (await Ok("draft_instructions", new { complete = true, language = "en" }))["result"]!;
        Assert.Empty(again["added"]!.AsArray());
        Assert.Empty(again["updated"]!.AsArray());
        var json = await Ok("get_project", new { });
        Assert.Contains("Cutting", json.ToJsonString());
    }

    [Fact]
    public async Task OnlyTheChosenPiecesArePrinted()
    {
        await Ok("open_sample", new { id = "mens-jeans" });
        var all = await Ok("export_pdf", new { path = Path.Combine(_dir, "all.pdf") });
        var one = await Ok("export_pdf", new { path = Path.Combine(_dir, "one.pdf"), pieces = new[] { "coin" } });
        Assert.InRange(one["sheets"]!["portrait"]!.GetValue<int>(), 1, 2);
        Assert.True(all["sheets"]!["portrait"]!.GetValue<int>() > 5);
        Assert.Contains("nosuch", await Fails("export_pdf", new { path = Path.Combine(_dir, "none.pdf"), pieces = new[] { "nosuch" } }));
    }

    [Fact]
    public async Task ARenderingCanBeCancelled()
    {
        await New();
        await Ok("add_rectangle_piece", new { name = "Curtain", id = "front", width = "300", height = "280" });
        await Ok("set_piece_properties", new { piece = "front", region = "front" });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        stop.CancelAfter(300);
        var time = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await _client.CallToolAsync("render_preview", new Dictionary<string, object?> { ["path"] = Path.Combine(_dir, "c.png") }, cancellationToken: stop.Token));
        // the server is free again at once
        await Ok("get_project");
        Assert.True(time.ElapsedMilliseconds < 8000, $"{time.ElapsedMilliseconds} ms");
        Assert.False(File.Exists(Path.Combine(_dir, "c.png")));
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
        Assert.Contains("the side (edge 4) is not sewn", (await Raw("check_pattern")).Text);
        await Ok("add_seam", new { pieceA = "bodicefront", edgeA = 3, pieceB = "bodiceback", edgeB = 3 });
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

    /// <summary>Trousers from blocks to a waistband with pockets and a fly, in one go.</summary>
    [Fact]
    public async Task AssistantsBuildTrousers()
    {
        await New("en", "men");
        var sizes = await Ok("add_sizes", new { table = "men", sizes = new[] { "S", "M", "L" } });
        Assert.Contains("\"added\":[\"S\",\"M\",\"L\"]", sizes.ToJsonString().Replace(" ", ""));
        Assert.Contains("Known", await Fails("add_sizes", new { table = "men", sizes = new[] { "38" } }));
        await Ok("insert_block", new { blockId = "trouser-front" });
        await Ok("insert_block", new { blockId = "trouser-back" });
        await Ok("add_seam", new { pieceA = "trouserfront", edgeA = 1, pieceB = "trouserback", edgeB = 1, moreA = new[] { "trouserfront:2", "trouserfront:3" }, moreB = new[] { "trouserback:2", "trouserback:3" } });
        await Ok("add_seam", new { pieceA = "trouserfront", edgeA = 5, pieceB = "trouserback", edgeB = 5, moreA = new[] { "trouserfront:6" }, moreB = new[] { "trouserback:6" } });
        // front to back at the crotch is not what trousers need
        var wrong = await Ok("add_seam", new { pieceA = "trouserfront", edgeA = 7, pieceB = "trouserback", edgeB = 7 });
        Assert.Contains("front to front", wrong.ToJsonString());
        await Ok("remove_seam", new { id = _session.Project!.Seams[^1].Id });
        // the whole centre as one seam becomes one seam per edge
        var crotch = await Ok("add_seam", new { pieceA = "trouserfront", edgeA = 7, pieceB = "trouserfront", edgeB = 7, moreA = new[] { "trouserfront:8" }, moreB = new[] { "trouserfront:8" } });
        Assert.Equal(2, crotch["result"]?["seams"]?.AsArray().Count ?? crotch["seams"]!.AsArray().Count);
        await Ok("add_seam", new { pieceA = "trouserback", edgeA = 7, pieceB = "trouserback", edgeB = 7 });
        await Ok("add_seam", new { pieceA = "trouserback", edgeA = 8, pieceB = "trouserback", edgeB = 8 });

        var pocket = (await Ok("add_slant_pocket", new { piece = "trouserfront", corner = "WS", down = "16" })).ToJsonString();
        Assert.Contains("pocketfacing", pocket);
        await Ok("add_waistband", new { edges = new[] { "trouserfront:0", "pocketfacing:1", "trouserback:0" }, height = "4" });
        var front = _session.Project!.FindPiece("trouserfront")!;
        var fly = await Ok("add_fly", new { piece = "trouserfront", edge = front.Outline.FindIndex(s => s.To == "W0"), length = "14" });
        Assert.Contains("flyshield", fly.ToJsonString());
        Assert.DoesNotContain("problems", (await Ok("evaluate")).ToJsonString());
        Assert.Empty(PatternCheck.Run(_session.Project!).Select(i => i.Message));
        Assert.True((await Ok("get_fit_report"))["fits"]!.GetValue<bool>());
        await Ok("undo");
        Assert.Null(_session.Project!.FindPiece("flyshield"));
    }

    /// <summary>A skirt with a zip in the centre back; the waistband opens there and says so when it does not.</summary>
    [Fact]
    public async Task AssistantsCloseASkirt()
    {
        await New("en", "women");
        await Ok("insert_block", new { blockId = "skirt" });
        await Ok("insert_block", new { blockId = "skirt-back" });
        var (front, back) = (_session.Project!.Pieces[0].Id, _session.Project.Pieces[1].Id);
        await Ok("add_seam", new { pieceA = front, edgeA = 1, pieceB = back, edgeB = 1, moreA = new[] { front + ":2" }, moreB = new[] { back + ":2" } });
        var edges = new[] { front + ":0", back + ":0" };
        var fold = _session.Project.Pieces[1].Outline.FindIndex(s => s.IsFold);
        Assert.Contains("runs down", await Fails("add_zip", new { piece = back, edge = 0 }));
        var zip = (await Ok("add_zip", new { piece = back, edge = fold, length = "20" })).ToJsonString();
        Assert.Contains("\"atSide\":false", zip.Replace(" ", ""));
        Assert.Contains("the zip is at the centre back", (await Ok("add_waistband", new { edges, opening = "Side" })).ToJsonString());
        await Ok("undo");
        var band = (await Ok("add_waistband", new { edges })).ToJsonString().Replace(" ", "");
        Assert.Contains("\"opening\":\"Back\"", band);
        Assert.DoesNotContain("thezipis", band);
        Assert.Empty(PatternCheck.Run(_session.Project!).Select(i => i.Message));
        var list = (await Ok("get_shopping_list")).ToJsonString().Replace(" ", "");
        Assert.Contains("\"sizeCm\":20", list);
        await Ok("update_material", new { id = _session.Project!.Materials[0].Id, cutFolded = true, foldLayout = "middle" });
        Assert.Contains("bothselvedgestothemiddle", (await Ok("get_shopping_list")).ToJsonString().Replace(" ", ""));
        Assert.Contains("foldLayout", await Fails("update_material", new { id = _session.Project!.Materials[0].Id, foldLayout = "third" }));
    }

    [Fact]
    public async Task CornersAreCutAndEdgesInserted()
    {
        await New("en", "women");
        await Ok("add_piece", new { name = "Flap", id = "flap" });
        await Ok("set_points", new { piece = "flap", points = new[] { new { name = "A", x = "0", y = "0" }, new { name = "B", x = "12", y = "0" }, new { name = "C", x = "12", y = "6" }, new { name = "D", x = "0", y = "6" } } });
        await Ok("set_outline", new { piece = "flap", points = new[] { "A", "B", "C", "D" } });
        var cut = (await Ok("cut_corner", new { piece = "flap", point = "C", before = "2", after = "3" })).ToJsonString();
        Assert.Contains("\"index\":2", cut.Replace(" ", ""));
        await Ok("set_point", new { piece = "flap", name = "E", x = "4", y = "-1" });
        await Ok("add_segment", new { piece = "flap", from = "A", to = "E", index = 0 });
        Assert.Equal(6, _session.Project!.FindPiece("flap")!.Outline.Count);
        Assert.Contains("out of range", await Fails("add_segment", new { piece = "flap", from = "A", to = "E", index = 40 }));
    }

    [Fact]
    public async Task AFitThatCannotBeMeasuredIsUnknown()
    {
        await New("pl", "women");
        await Ok("insert_block", new { blockId = "rectangle" });
        var report = await Ok("get_fit_report");
        Assert.Equal("unknown", report["fits"]!.GetValue<string>());
        // the note is in the language of the project
        Assert.Matches("[ąćęłńóśźż]", report["sizes"]![0]!.ToString() is var text ? System.Text.RegularExpressions.Regex.Unescape(text) : "");
    }

    [Fact]
    public async Task ShapePiecesAndEdgeLengths()
    {
        await New();
        var made = await Ok("add_shape_piece", new { name = "Pocket", width = 14, height = "16", bottom = "Pointed", bottomSize = "3" });
        Assert.Contains("\"to\":\"P\"", made.ToJsonString().Replace(" ", ""));
        var project = (await Raw("get_project", new { detail = "full" })).Text;
        Assert.Contains("pocket_width", project);
        Assert.Contains("Pointed", await Fails("add_shape_piece", new { name = "x", width = "14", height = "16", bottom = "wavy" }));
        Assert.Contains("between 0", await Fails("add_shape_piece", new { name = "x", width = "0", height = "16" }));

        await Ok("add_shape_piece", new { name = "Strap", width = "4", height = "20", namedVariables = false });
        await Ok("set_edge_length", new { piece = "Strap", index = 1, length = "waist/4" });
        Assert.Contains("waist/4", (await Ok("get_piece", new { piece = "Strap" })).ToJsonString());
        await Ok("remove_segment", new { piece = "Pocket", index = 2, joinNeighbours = true });
        Assert.Equal(4, (await Ok("get_piece", new { piece = "Pocket" }))["outline"]!.AsArray().Count);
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
    public async Task ADrawnFrontBecomesAGradedTopWithMatchingNotches()
    {
        await New();
        await Ok("add_piece", new { name = "Front", id = "front" });
        await Ok("set_points", new { piece = "front", points = new[] { "A;0;8", "B;7;0", "C;19;4", "D;25;23", "E;26;60", "F;0;60" }.Select(x => x.Split(';')).Select(x => new { name = x[0], x = x[1], y = x[2] }) });
        await Ok("set_outline", new { piece = "front", points = new[] { "A", "B", "C", "D", "E", "F" } });
        var placed = (await Ok("place_piece", new { piece = "front" }))["result"]!;
        Assert.Equal("front", placed["region"]!.GetValue<string>());
        Assert.True(placed["cutOnFold"]!.GetValue<bool>());
        await Ok("set_grain", new { piece = "front", alongEdge = 4 });
        Assert.Equal(5, (await Ok("suggest_links", new { piece = "front" }))["links"]!.AsArray().Count);
        var links = (await Ok("link_piece_to_measurements", new { piece = "front", formulas = new { width = "chest/5", length = "backLength" } }))["result"]!["links"]!.AsArray();
        Assert.Equal(["chest/5 + 5", "backLength + 15"], links.Select(l => l!["formula"]!.GetValue<string>()));
        Assert.Contains("no body measurement", await Fails("link_edge_to_measurement", new { piece = "front", edge = 1, formula = "12" }));
        await Ok("link_edge_to_measurement", new { piece = "front", edge = 1 });
        var back = (await Ok("make_back_from_front", new { piece = "front" }))["result"]!;
        Assert.Equal("Back", back["back"]!["name"]!.GetValue<string>());
        var side = back["seams"]!.AsArray().Single(x => x!["name"]!.GetValue<string>() == "Side seams")!["id"]!.GetValue<string>();
        var walk = (await Ok("add_seam_notches", new { seam = side, at = new[] { 10, 25 } }))["result"]!;
        Assert.Equal(2, walk["notchesA"]!.AsArray().Count);
        walk = await Ok("walk_seam", new { seam = side, fromOtherEnd = true });
        Assert.Equal(0, walk["drift"]!.GetValue<double>());
        Assert.All(walk["notchesB"]!.AsArray(), n => Assert.True(n!["ok"]!.GetValue<bool>()));
        await Fails("add_seam_notches", new { seam = side, at = new[] { 500 } });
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
        var mentioned = Regex.Matches(texts, @"\b(?:get|list|open|new|save|set|add|remove|update|insert|export|render|check|transfer|curve|split|apply|cut)_[a-z_]+\b").Select(m => m.Value).ToHashSet();
        Assert.Empty(mentioned.Except(tools));
        Assert.Contains("chest=klatka", Guide.Text);
    }

    [Fact]
    public async Task AWaistbandGoesRoundTheWholeWaistOrWarns()
    {
        await Ok("new_project", new { path = File1, name = "Skirt", audience = "women", language = "en", size = "42" });
        await Ok("insert_block", new { blockId = "skirt" });
        await Ok("insert_block", new { blockId = "skirt-back" });
        var alone = (await Ok("add_waistband", new { edges = new[] { "skirt:0" } }))["result"]!;
        Assert.Contains("too short", alone["warning"]!.GetValue<string>());
        await Ok("undo");
        await Ok("add_seam", new { pieceA = "skirt", edgeA = 1, pieceB = "skirtback", edgeB = 1 });
        var made = (await Ok("add_waistband", new { edges = new[] { "skirt:0" } }))["result"]!;
        Assert.Equal(["skirt:0", "skirtback:0"], made["waist"]!.AsArray().Select(e => e!.GetValue<string>()).Order());
        Assert.DoesNotContain("too short", made["warning"]!.GetValue<string>());
        Assert.NotNull(made["interfacing"]);
    }

    [Fact]
    public async Task BadFilesAreExplainedAndChangeNothing()
    {
        await New();
        string At(string name, string text) { var f = Path.Combine(_dir, name); File.WriteAllText(f, text); return f; }
        Assert.Contains("Check the absolute path", await Fails("open_project", new { path = Path.Combine(_dir, "missing.swcad") }));
        Assert.Contains("not a SewingCAD project", await Fails("open_project", new { path = At("package.json", "{\"name\":\"x\"}") }));
        Assert.Contains("Not a valid project JSON", await Fails("open_project", new { path = At("empty.swcad", "") }));
        Assert.Contains("choose another path", await Fails("open_project", new { path = _dir }));
        Assert.Contains("JPEG and PNG", await Fails("set_underlay", new { path = At("photo.jpg", "") }));
        await Ok("add_instruction_step", new { title = "One", body = "Sew." });
        var png = new SewingCAD.Core.Rendering.RasterImage(200, 200).ToPng();
        for (var i = 60; i < png.Length - 20; i++) png[i] = 0x55;
        var damaged = Path.Combine(_dir, "damaged.png");
        File.WriteAllBytes(damaged, png);
        Assert.Contains("damaged", await Fails("add_step_image", new { index = 0, path = damaged }));
        Assert.Equal(File1, _session.Path);

        // a save that fails leaves the session with its file
        Directory.CreateDirectory(Path.Combine(_dir, "folder.swcad"));
        await Fails("save_project", new { path = Path.Combine(_dir, "folder.swcad") });
        Assert.Equal(File1, _session.Path);
        await Ok("set_project_info", new { name = "Still here" });
        Assert.Equal("Still here", ProjectSerializer.Load(File1).Name);
    }

    [Fact]
    public async Task TheAgentHearsWhenTheEarlierVersionIsNotKept()
    {
        await New();
        // a file where the folder should be
        var blocked = Path.Combine(_dir, "blocked");
        File.WriteAllText(blocked, "");
        _session.History = new VersionHistory(blocked);
        await Ok("open_project", new { path = File1 });
        Assert.Contains("could not be kept", (await Raw("set_project_info", new { name = "A" })).Note);
        Assert.Null((await Raw("set_project_info", new { name = "B" })).Note);
        Assert.Equal("B", ProjectSerializer.Load(File1).Name);
    }

    [Fact]
    public async Task TheIdOfTheFileOutlivesUndoAndReplacing()
    {
        _session.History = new VersionHistory(Path.Combine(_dir, "history"));
        await New();
        await Ok("open_project", new { path = File1 });
        await Ok("set_project_info", new { name = "A" });
        var id = ProjectSerializer.ReadId(File1);
        Assert.NotNull(id);
        await Ok("undo");
        Assert.Equal(id, ProjectSerializer.ReadId(File1));
        var moved = Path.Combine(_dir, "moved.swcad");
        File.Move(File1, moved);
        await Ok("open_project", new { path = moved });
        Assert.Single(JsonNode.Parse((await Raw("list_versions")).Text)!.AsArray());
    }

    [Fact]
    public async Task ACordHasALengthOfItsOwn()
    {
        await New();
        await Ok("add_rectangle_piece", new { name = "Hood", id = "h", width = "30", height = "40" });
        var id = (await Ok("add_accessory", new { type = "drawstring", piece = "h", x = "1", y = "1", x2 = "1", y2 = "21", size = 0.8, length = "100 + 40" }))["result"]!["id"]!.GetValue<string>();
        async Task<(double Width, double Length)> Listed()
        {
            var n = (await Ok("get_shopping_list", new { }))["notions"]![0]!;
            return (n["widthCm"]!.GetValue<double>(), n["lengthCm"]!.GetValue<double>());
        }
        Assert.Equal((0.8, 140), await Listed());
        await Ok("update_accessory", new { id, length = "" });
        Assert.Equal((0.8, 20), await Listed());
        Assert.Contains("length is only for", await Fails("update_accessory", new { id, type = "zipper", length = "20" }));
    }
}
