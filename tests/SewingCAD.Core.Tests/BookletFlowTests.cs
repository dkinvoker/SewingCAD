using System.Numerics;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Tests;

public class BookletFlowTests
{
    private static PdfDocument Booklet(Project p) =>
        BookletExporter.Export(ProjectEvaluator.Evaluate(p), new BookletOptions { Language = "pl", Illustrations = false });

    /// <summary>The words of a text as they stand in the page: letters beyond ASCII are escaped.</summary>
    private static bool Shows(PdfDocument doc, string text) => doc.Pages.Any(p => p.Content.Contains(PdfText.Literal(text)[1..^1], StringComparison.Ordinal));

    [Theory]
    [InlineData("mens-shirt", 12)] // 18 before
    [InlineData("mens-jeans", 11)] // 13 before
    [InlineData("womens-a-line-skirt", 6)] // 8 before
    public void Booklet_fills_its_pages_and_draws_the_cutting_plan_once(string id, int pages)
    {
        var p = SampleLibrary.Load(id);
        Assert.Contains(p.Instructions.SelectMany(s => s.Figures), f => f.Kind == FigureKinds.Cutting);
        var doc = Booklet(p);
        Assert.InRange(doc.Pages.Count, 4, pages);
        Assert.True(Shows(doc, "Układ elementów na tkaninie: plan krojenia, strona "));
        Assert.False(Shows(doc, "brzegi tkaniny razem")); // written only on the small drawing of the plan in a step
    }

    [Fact]
    public void Step_that_sews_on_notions_shows_their_pieces_laid_flat()
    {
        var p = SampleLibrary.Load("mens-shirt");
        p.Instructions.Clear();
        p.Instructions.Add(new InstructionStep { Title = "Dodatki", Body = "Przyszyj.", Pieces = [p.Accessories[0].PieceId] });
        Assert.True(Shows(Booklet(p), "Rys. 1.1 "));
        p.Instructions[0].Pieces = [.. p.Pieces.Select(x => x.Id)];
        Assert.False(Shows(Booklet(p), "Rys. 1.1 ")); // the whole garment is shown on the mannequin
    }

    [Fact]
    public void Polish_and_English_quotes_reach_the_paper()
    {
        var codes = "„”“’‘…–—•−\"'.".Select(PdfText.Encode).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.DoesNotContain((byte)'?', codes);
        Assert.Equal("quotedblbase", PdfText.ExtraGlyphNames[PdfText.Encode('„') - 128]);
        Assert.Equal("quotedblright", PdfText.ExtraGlyphNames[PdfText.Encode('”') - 128]);
        Assert.Equal("ellipsis", PdfText.ExtraGlyphNames[PdfText.Encode('…') - 128]);
        Assert.Equal(0xAB, PdfText.Encode('«'));
        Assert.Equal(3.33, PdfText.MeasureWidth("„", 10), 2);
    }

    [Theory]
    [InlineData("Oxford błękitny", "oxford", 130, "Oxford błękitny (130 g/m²)")]
    [InlineData("Wełna butelkowa zieleń", "wool", 260, "Wełna butelkowa zieleń (260 g/m²)")]
    [InlineData("Podszewka kieszeni", "cotton", 120, "Podszewka kieszeni (bawełna, 120 g/m²)")]
    [InlineData("Flizelina", "cotton", 40, "Flizelina (40 g/m²)")]
    [InlineData("Tkanina główna", "linen", null, "Tkanina główna (len)")]
    public void Fabric_type_is_not_repeated_after_its_name(string name, string fabric, int? gsm, string expected) =>
        Assert.Equal(expected, BookletExporter.FabricText(new Material { Name = name, Fabric = fabric, Gsm = gsm }, true));

    [Fact]
    public void Blind_hem_is_not_drawn_as_twin_needle_stitching()
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("womens-a-line-skirt"));
        string Texts(StepFigure f) => string.Join("|", FigureRenderer.Render(ev, f, new FigureStyle { Language = "pl" }).Items.OfType<TextPrimitive>().Select(t => t.Text));
        Assert.Contains("podwójną igłą", Texts(FigureFactory.Section(SectionTypes.SingleFoldHem, "Podwinięcie")));
        Assert.DoesNotContain("podwójną igłą", Texts(FigureFactory.Section(SectionTypes.SingleFoldHem, "Dół podłożony ściegiem krytym")));
        Assert.Contains("ściegu nie widać", Texts(FigureFactory.Section(SectionTypes.BlindHem)));
        Assert.Contains("taśma zamka", Texts(FigureFactory.Section(SectionTypes.InvisibleZip)));
        Assert.Contains("taśma zamka", Texts(FigureFactory.Section(SectionTypes.TopstitchedZip)));
    }

    [Fact]
    public void Zip_is_drawn_from_the_step_that_sews_it_in()
    {
        var p = SampleLibrary.Load("womens-a-line-skirt");
        var ev = ProjectEvaluator.Evaluate(p);
        var zip = p.Accessories.Single(a => a.Type == AccessoryTypes.Zipper);
        int Shapes(int step)
        {
            var figure = p.Instructions[step].Figures.First(f => f.Kind == FigureKinds.Diagram && f.Pieces.Any(x => x.PieceId == zip.PieceId));
            return FigureRenderer.Render(ev, figure).Items.OfType<PolylinePrimitive>().Count(x => x.Fill == "#F3F4F6");
        }
        var sewn = p.Instructions.FindIndex(s => s.Title.Contains("zamek"));
        Assert.Equal(0, Shapes(sewn - 1));
        Assert.Equal(1, Shapes(sewn));
        Assert.Equal(1, Shapes(sewn + 1));
    }

    [Fact]
    public void Pattern_picture_has_dashes_and_no_construction_points()
    {
        Assert.NotEmpty(StrokeFont.LayoutPoints("–", 0, 0, 10));
        var img = PatternImage.Render(ProjectEvaluator.Evaluate(SampleLibrary.Load("womens-a-line-skirt")), 600, 450);
        var orange = img.Pixels.Count(c => ((c >> 16) & 255) > 215 && ((c >> 8) & 255) is > 110 and < 145 && (c & 255) < 60);
        Assert.Equal(0, orange);
    }

    [Fact]
    public void Collar_keeps_its_points()
    {
        var drape = GarmentDrape.GetOrSimulate(SampleLibrary.Load("mens-shirt"));
        var collar = drape.Pieces.Single(p => p.Instance.Piece.Source.Id == "collar");
        var rest = collar.Mesh.Rest;
        float left = rest.Min(q => q.X), right = rest.Max(q => q.X);
        double flat = 0, worn = 0;
        for (var t = 0; t < collar.Indices.Length; t += 3)
        {
            int a = collar.Indices[t], b = collar.Indices[t + 1], c = collar.Indices[t + 2];
            var x = (rest[a].X + rest[b].X + rest[c].X) / 3;
            if (x > left + 1.5f && x < right - 1.5f) continue;
            flat += Math.Abs((rest[b].X - rest[a].X) * (rest[c].Y - rest[a].Y) - (rest[b].Y - rest[a].Y) * (rest[c].X - rest[a].X));
            worn += Vector3.Cross(collar.Positions[b] - collar.Positions[a], collar.Positions[c] - collar.Positions[a]).Length();
        }
        Assert.InRange(worn / flat, 0.7, 1.5);
    }

    [Fact]
    public void Waistband_with_a_curved_seam_lies_in_the_small_of_the_back()
    {
        var drape = GarmentDrape.GetOrSimulate(SampleLibrary.Load("mens-jeans"));
        var band = drape.Pieces.Single(p => p.Instance.Region == "waistband");
        Assert.InRange(band.Positions.Max(q => drape.Mannequin.Sample(q, out _)), 0, 1);
    }
}
