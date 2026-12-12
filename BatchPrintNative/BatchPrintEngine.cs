
using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using PDFtoImage;
using SkiaSharp;

namespace BatchPrintNative;

internal static class BatchPrintEngine
{
    public static void PrintPdf(
        string file,
        string printer,
        int copies,
        string paper,
        string orientation,
        string color)
    {
        using var stream = File.OpenRead(file);

        // PDFium renders each PDF page into a bitmap.
        using var document = new MemoryStream();

        var pages = Conversion.ToImages(stream).ToList();

        try
        {
            PrintBitmaps(
                pages,
                printer,
                copies,
                paper,
                orientation,
                color);
        }
        finally
        {
            foreach (var page in pages)
                page.Dispose();
        }
    }

    public static void PrintImage(
        string file,
        string printer,
        int copies,
        string paper,
        string orientation,
        string color,
        bool fit)
    {
        using var image = Image.FromFile(file);
        using var bitmap = new Bitmap(image);

        PrintBitmaps(
            new[] { bitmap },
            printer,
            copies,
            paper,
            orientation,
            color,
            fit);
    }

    private static void PrintBitmaps(
        System.Collections.Generic.IEnumerable<Bitmap> pages,
        string printer,
        int copies,
        string paper,
        string orientation,
        string color,
        bool fit = true)
    {
        using var printDocument = new PrintDocument();

        printDocument.PrinterSettings.PrinterName = printer;

        if (!printDocument.PrinterSettings.IsValid)
            throw new InvalidOperationException(
                $"Printer '{printer}' is not available.");

        printDocument.PrinterSettings.Copies =
            checked((short)copies);

        printDocument.DefaultPageSettings.Color =
            color != "Grayscale";

        if (orientation == "Landscape")
            printDocument.DefaultPageSettings.Landscape = true;
        else if (orientation == "Portrait")
            printDocument.DefaultPageSettings.Landscape = false;

        var availablePaper = printDocument.PrinterSettings.PaperSizes
            .Cast<PaperSize>()
            .FirstOrDefault(p =>
                string.Equals(
                    p.PaperName,
                    paper,
                    StringComparison.OrdinalIgnoreCase));

        if (availablePaper != null)
            printDocument.DefaultPageSettings.PaperSize = availablePaper;

        var pageList = pages.ToList();
        int pageIndex = 0;

        printDocument.PrintPage += (_, e) =>
        {
            if (pageIndex >= pageList.Count)
            {
                e.HasMorePages = false;
                return;
            }

            var page = pageList[pageIndex];

            float printableWidth = e.MarginBounds.Width;
            float printableHeight = e.MarginBounds.Height;

            float scale = Math.Min(
                printableWidth / page.Width,
                printableHeight / page.Height);

            if (!fit)
                scale = Math.Min(1f, scale);

            float width = page.Width * scale;
            float height = page.Height * scale;

            float x = e.MarginBounds.Left +
                      (printableWidth - width) / 2f;

            float y = e.MarginBounds.Top +
                      (printableHeight - height) / 2f;

            e.Graphics.DrawImage(
                page,
                x,
                y,
                width,
                height);

            pageIndex++;

            e.HasMorePages = pageIndex < pageList.Count;
        };

        printDocument.Print();
    }
}
