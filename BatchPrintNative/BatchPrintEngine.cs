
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
                bitmaps,
                printer,
                copies,
                paper,
                orientation,
                color,
                true);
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
            printer,
            copies,
            paper,
            orientation,
            color,
            fit);
    }

    private static PaperSize FindPaperSize(
        PrinterSettings settings,
        string paper)
    {
        var sizes = settings.PaperSizes
            .Cast<PaperSize>()
            .ToList();

        var named = sizes.FirstOrDefault(p =>
            p.PaperName.Contains(
                paper,
                StringComparison.OrdinalIgnoreCase));

        if (named != null)
            return named;

        int targetWidth;
        int targetHeight;

        switch (paper)
        {
            case "A5":
                targetWidth = 583;
                targetHeight = 827;
                break;

            case "A3":
                targetWidth = 1169;
                targetHeight = 1654;
                break;

            case "Letter":
                targetWidth = 850;
                targetHeight = 1100;
                break;

            case "Legal":
                targetWidth = 850;
                targetHeight = 1400;
                break;

            default:
                targetWidth = 827;
                targetHeight = 1169;
                break;
        }

        var matched = sizes.FirstOrDefault(p =>
            (Math.Abs(p.Width - targetWidth) <= 15 &&
             Math.Abs(p.Height - targetHeight) <= 15)
            ||
            (Math.Abs(p.Width - targetHeight) <= 15 &&
             Math.Abs(p.Height - targetWidth) <= 15));

        if (matched == null)
        {
            throw new InvalidOperationException(
                $"The selected printer does not report a supported " +
                $"{paper} paper size. Available sizes: " +
                string.Join(", ", sizes.Select(p => p.PaperName)));
        }

        return matched;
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

        document.PrinterSettings.Copies =
            checked((short)copies);

        document.DefaultPageSettings.PaperSize =
            FindPaperSize(document.PrinterSettings, paper);

        // Zero application-added margins.
        document.DefaultPageSettings.Margins =
            new Margins(0, 0, 0, 0);

        document.OriginAtMargins = false;

        document.DefaultPageSettings.Color =
            color != "Grayscale";

        // Set orientation before printing.
        if (orientation == "Landscape")
        {
            document.DefaultPageSettings.Landscape = true;
        }
        else if (orientation == "Portrait")
        {
            document.DefaultPageSettings.Landscape = false;
        }
        else
        {
            document.DefaultPageSettings.Landscape =
                pages[0].Width > pages[0].Height;
        }

        int pageIndex = 0;

        document.PrintPage += (_, e) =>
        {
            if (pageIndex >= pages.Count)
            {
                e.HasMorePages = false;
                return;
            }

            Bitmap page = pages[pageIndex];

            // PageBounds and MarginBounds use printer page units.
            // Zero margins allow the maximum available page area.
            Rectangle bounds = e.MarginBounds;

            float availableWidth = bounds.Width;
            float availableHeight = bounds.Height;

            if (availableWidth <= 0 || availableHeight <= 0)
                throw new InvalidOperationException(
                    "The printer returned an invalid page area.");

            // Fit the complete document without distortion.
            float scale = Math.Min(
                availableWidth / page.Width,
                availableHeight / page.Height);

            if (!fit)
                scale = Math.Min(scale, 1f);

            float width = page.Width * scale;
            float height = page.Height * scale;

            // Centre the document on the printable page.
            float x = bounds.Left +
                (availableWidth - width) / 2f;

            float y = bounds.Top +
                (availableHeight - height) / 2f;

            e.Graphics.DrawImage(
                page,
                x,
                y,
                width,
                height);

            pageIndex++;

            e.HasMorePages = pageIndex < pages.Count;
        };

        document.Print();
    }
}
