using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace FloodDestruction.Services.Reports;

/// <summary>Creates the PDF assessment report with the open-source MigraDoc library.</summary>
public sealed class ReportBuilder(DistrictCatalog districts, AnalysisStorage storage, ISatelliteImagerySource source)
{
    private static readonly Color Ink = new(0x14, 0x21, 0x2E), Muted = new(0x5B, 0x67, 0x73), Rule = new(0xD5, 0xDA, 0xDF), Cobalt = new(0x1C, 0x3F, 0xAA);

    static ReportBuilder() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    public (string FileName, byte[] Content) Build(AnalysisRecord analysis)
    {
        var p = analysis.Parameters;
        var s = analysis.Summary!;
        var name = districts.NameOf(p.DistrictCode);

        var document = new Document { Info = { Title = $"Flood assessment: {name}", Author = "Floodscape" } };
        var normal = document.Styles[StyleNames.Normal]!;
        (normal.Font.Name, normal.Font.Size, normal.Font.Color) = ("Arial", 9.5, Ink);
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(5);
        var heading = document.Styles[StyleNames.Heading1]!;
        (heading.Font.Size, heading.Font.Bold, heading.Font.Color) = (13, true, Cobalt);
        (heading.ParagraphFormat.SpaceBefore, heading.ParagraphFormat.SpaceAfter, heading.ParagraphFormat.KeepWithNext) = (Unit.FromPoint(14), Unit.FromPoint(5), true);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromCentimeter(2);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);
        var footer = section.Footers.Primary.AddParagraph($"Floodscape. Generated {DateTime.UtcNow:d MMMM yyyy HH:mm} UTC. Analysis {analysis.Id}. Page ");
        footer.AddPageField();
        (footer.Format.Font.Size, footer.Format.Font.Color) = (7.5, Muted);

        var title = section.AddParagraph($"Flood assessment: {name} district");
        (title.Format.Font.Size, title.Format.Font.Bold, title.Format.SpaceAfter) = (20, true, Unit.FromPoint(2));
        var subtitle = section.AddParagraph($"Sindh, Pakistan. Before: {Text.Period(p.PreStart, p.PreEnd)}. After: {Text.Period(p.PostStart, p.PostEnd)}.");
        (subtitle.Format.Font.Color, subtitle.Format.SpaceAfter) = (Muted, Unit.FromPoint(10));

        section.AddParagraph($"Sentinel-1 radar images show {Text.Hectares(s.FloodAreaHa)} ({Text.SquareKm(s.FloodAreaHa)}) of newly flooded land, " +
                             $"{Text.Percent(s.FloodAreaHa, s.DistrictAreaHa)} of the district. Images cover {s.CoveragePercent:F0}% of the district in both periods.");

        section.AddParagraph("Results", StyleNames.Heading1);
        var results = Table(section, [5.2, 3.6, 3.4, 4.8], "Measure", "In flood extent", "District total", "Source and date");
        Row(results, "Flooded land", Text.Hectares(s.FloodAreaHa), Text.Hectares(s.DistrictAreaHa), "Sentinel-1, " + Dates(analysis, ScenePeriod.Post));
        foreach (var item in analysis.Exposure)
            Row(results, Text.ExposureName(item.Category), Text.Value(item), Text.Total(item), $"{item.Dataset}, {item.DatasetDate}");
        Note(section, "Exposure means that people or land lie inside the detected flood extent. It is not verified damage. No ground survey data was used.");

        section.AddParagraph("Maps", StyleNames.Heading1);
        var maps = section.AddTable();
        for (var i = 0; i < 3; i++) maps.AddColumn(Unit.FromCentimeter(17 / 3.0));
        var pictures = maps.AddRow();
        var captions = maps.AddRow();
        pictures.KeepWith = 1;
        // The district shape decides whether width or height limits the picture.
        var ratio = (s.East - s.West) * Math.Cos((s.North + s.South) / 2 * Math.PI / 180) / (s.North - s.South);
        var width = Math.Min(5.4, 8.5 * ratio);
        foreach (var (index, layer, caption) in new[]
                 {
                     (0, MapLayer.ReportPre, $"Before: Sentinel-1 {p.Polarization}, {Dates(analysis, ScenePeriod.Pre)}"),
                     (1, MapLayer.ReportPost, $"After: Sentinel-1 {p.Polarization}, {Dates(analysis, ScenePeriod.Post)}"),
                     (2, MapLayer.ReportFlood, "Flood extent (blue) and permanent water (dark blue)"),
                 })
        {
            var picture = pictures.Cells[index].AddParagraph().AddImage(storage.LayerPath(analysis.Id, layer));
            picture.LockAspectRatio = true;
            picture.Width = Unit.FromCentimeter(width);
            var text = captions.Cells[index].AddParagraph(caption);
            (text.Format.Font.Size, text.Format.Font.Color) = (8, Muted);
        }

        section.AddParagraph("Satellite images used", StyleNames.Heading1);
        var scenes = Table(section, [1.7, 4.1, 3.0, 3.6, 4.6], "Period", "Acquired (UTC)", "Satellite", "Track", "Mode and polarisation");
        foreach (var scene in analysis.Scenes)
            Row(scenes, scene.Period == ScenePeriod.Pre ? "Before" : "After", $"{scene.AcquiredUtc:d MMM yyyy HH:mm}", scene.Platform,
                $"{scene.RelativeOrbit}, {scene.OrbitState}", $"{scene.InstrumentMode}, {scene.Polarizations}");

        section.AddParagraph("Method", StyleNames.Heading1);
        foreach (var step in Text.Method(p, s.PixelSizeMetres)) Bullet(section, step);

        section.AddParagraph("Limitations", StyleNames.Heading1);
        foreach (var limit in Text.Limitations) Bullet(section, limit);

        section.AddParagraph("Data sources", StyleNames.Heading1);
        foreach (var item in Text.Sources(source.Name)) Bullet(section, $"{item.Name}: {item.Use}. {item.Licence}.");

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return ($"flood-report-{p.DistrictCode}-{p.PostStart:yyyyMMdd}-{p.PostEnd:yyyyMMdd}.pdf", stream.ToArray());
    }

    private static string Dates(AnalysisRecord analysis, ScenePeriod period) => string.Join(" and ",
        analysis.Scenes.Where(s => s.Period == period).Select(s => DateOnly.FromDateTime(s.AcquiredUtc)).Distinct().Order().Select(d => $"{d:d MMM yyyy}"));

    private static Table Table(Section section, double[] widths, params string[] headers)
    {
        var table = section.AddTable();
        table.Format.Font.Size = 8.5;
        table.Format.SpaceAfter = 0;
        (table.TopPadding, table.BottomPadding, table.LeftPadding) = (Unit.FromPoint(3), Unit.FromPoint(3), 0);
        foreach (var width in widths) table.AddColumn(Unit.FromCentimeter(width));
        var header = Row(table, headers);
        (header.HeadingFormat, header.Format.Font.Bold) = (true, true);
        return table;
    }

    private static Row Row(Table table, params string[] cells)
    {
        var row = table.AddRow();
        (row.Borders.Bottom.Width, row.Borders.Bottom.Color) = (0.5, Rule);
        for (var i = 0; i < cells.Length; i++) row.Cells[i].AddParagraph(cells[i]);
        return row;
    }

    private static void Note(Section section, string text)
    {
        var note = section.AddParagraph(text);
        (note.Format.Font.Color, note.Format.SpaceBefore) = (Muted, Unit.FromPoint(6));
    }

    private static void Bullet(Section section, string text)
    {
        var item = section.AddParagraph(text);
        item.Format.ListInfo = new ListInfo { ListType = ListType.BulletList1 };
        (item.Format.LeftIndent, item.Format.FirstLineIndent, item.Format.SpaceAfter) = (Unit.FromCentimeter(0.5), Unit.FromCentimeter(-0.5), Unit.FromPoint(2));
    }
}
