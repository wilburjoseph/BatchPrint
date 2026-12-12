
using System;
using System.Collections.Generic;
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
        var bitmaps = new List<Bitmap>();

        try
        {
            using (var stream = File.OpenRead(file))
            {
                var renderedPages = Conversion.ToImages(stream);

                foreach (var page in renderedPages)
                {
                    try
                    {
                        using var encoded = page.Encode(
                            SKEncodedImageFormat.Png, 100);

                        using var imageStream = encoded.AsStream();
                        using var temporary = new Bitmap(imageStream);

                        bitmaps.Add(new Bitmap(temporary));
                    }
                    finally
                    {
                        page.Dispose();
                    }
                }
            }

            if (bitmaps.Count == 0)
                throw new InvalidOperationException(
                    "The PDF contains no printable pages.");

            PrintBitmaps(
                bitmaps, printer, copies, paper,
                orientation, color, true);
        }
        finally
        {
            foreach (var bitmap in bitmaps)
                bitmap.Dispose();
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
        using var source = Image.FromFile(file);
        using var bitmap = new Bitmap(source);

        PrintBitmaps(
            new List<Bitmap> { bitmap },
            printer, copies, paper,
            orientation, color, fit);
    }

    private static void PrintBitmaps(
        List<Bitmap> pages,
        string printer,
        int copies,
        string paper,
        string orientation,
        string color,
        bool fit)
    {
        using var document = new PrintDocument();

        document.PrinterSettings.PrinterName = printer;

        if (!document.PrinterSettings.IsValid)
            throw new InvalidOperationException(
                $"Printer '{printer}' is not available.");

        document.PrinterSettings.Copies = checked((short)copies);

        document.DefaultPageSettings.Color =
            color != "Grayscale";

        if (orientation == "Landscape")
            document.DefaultPageSettings.Landscape = true;
        else if (orientation == "Portrait")
            document.DefaultPageSettings.Landscape = false;

        var selectedPaper = document.PrinterSettings.PaperSizes
            .Cast<PaperSize>()
            .FirstOrDefault(p =>
                string.Equals(
                    p.PaperName,
                    paper,
                    StringComparison.OrdinalIgnoreCase));

        if (selectedPaper != null)
            document.DefaultPageSettings.PaperSize = selectedPaper;

        int pageIndex = 0;

        document.PrintPage += (_, e) =>
        {
            if (pageIndex >= pages.Count)
            {
                e.HasMorePages = false;
                return;
            }

            var page = pages[pageIndex];

            float availableWidth = e.MarginBounds.Width;
            float availableHeight = e.MarginBounds.Height;

            float scale = Math.Min(
                availableWidth / page.Width,
                availableHeight / page.Height);

            if (!fit)
                scale = Math.Min(scale, 1f);

            float width = page.Width * scale;
            float height = page.Height * scale;

            float x = e.MarginBounds.Left +
                      (availableWidth - width) / 2f;

            float y = e.MarginBounds.Top +
                      (availableHeight - height) / 2f;

            e.Graphics.DrawImage(page, x, y, width, height);

            pageIndex++;
            e.HasMorePages = pageIndex < pages.Count;
        };

        document.Print();
    }
}
