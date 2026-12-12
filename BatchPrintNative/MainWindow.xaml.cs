
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Printing;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace BatchPrintNative;

public sealed class QueueEntry
{
    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Extension => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    public string Parent => System.IO.Path.GetDirectoryName(Path) ?? "";

    public QueueEntry(string path) => Path = path;
}

public partial class MainWindow : Window
{
    private static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".jpg", ".jpeg", ".png" };

    private readonly ObservableCollection<QueueEntry> _queue = new();
    private bool _printing;

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetDefaultPrinter(string? name);

    public MainWindow()
    {
        InitializeComponent();
        QueueList.ItemsSource = _queue;
        LoadPrinters();
        UpdateCount();
    }


private void LoadPrinters()
{
    PrinterBox.Items.Clear();

    try
    {
        // Enumerate all printers installed for the current Windows user,
        // including network printer connections.
        var printers = Forms.PrinterSettings.InstalledPrinters;

        foreach (string printerName in printers)
        {
            if (!string.IsNullOrWhiteSpace(printerName))
            {
                PrinterBox.Items.Add(printerName);
            }
        }

        // Select the current Windows default printer.
        var defaultPrinter = new Forms.PrinterSettings().PrinterName;

        if (!string.IsNullOrWhiteSpace(defaultPrinter) &&
            PrinterBox.Items.Contains(defaultPrinter))
        {
            PrinterBox.SelectedItem = defaultPrinter;
        }
        else if (PrinterBox.Items.Count > 0)
        {
            PrinterBox.SelectedIndex = 0;
        }

        if (PrinterBox.Items.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "No installed printers were detected.",
                "Printer discovery",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
    catch (Exception ex)
    {
        System.Windows.MessageBox.Show(
            "Unable to enumerate Windows printers:\n\n" + ex.Message,
            "Printer discovery error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
    {
        PrinterBox.Items.Clear();

        try
        {
            var server = new LocalPrintServer();

            foreach (var q in server.GetPrintQueues())
                PrinterBox.Items.Add(q.Name);

            var defaultQueue = server.DefaultPrintQueue?.Name;

            if (defaultQueue != null && PrinterBox.Items.Contains(defaultQueue))
                PrinterBox.SelectedItem = defaultQueue;
            else if (PrinterBox.Items.Count > 0)
                PrinterBox.SelectedIndex = 0;
        }
        catch { }
    }

  private void AddFiles_Click(object sender, RoutedEventArgs e)
{
    var dlg = new Microsoft.Win32.OpenFileDialog
    {
        Multiselect = true,
        Filter = "Supported files|*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.jpg;*.jpeg;*.png|All files|*.*"
    };

    if (dlg.ShowDialog() == true)
    {
        AddPaths(dlg.FileNames);
    }
}

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = "Select a folder to scan recursively"
        };

        if (dlg.ShowDialog() == Forms.DialogResult.OK)
            AddPaths(new[] { dlg.SelectedPath });
    }

    private void Queue_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
    }

    private void Queue_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] paths)
            AddPaths(paths);
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        var existing = _queue.Select(x => x.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in paths)
        {
            if (Directory.Exists(raw))
            {
                foreach (var file in EnumerateFolderInOrder(raw))
                {
                    if (existing.Add(file))
                        _queue.Add(new QueueEntry(file));
                }
            }
            else if (File.Exists(raw) &&
                     Supported.Contains(System.IO.Path.GetExtension(raw)) &&
                     existing.Add(raw))
            {
                _queue.Add(new QueueEntry(raw));
            }
        }

        UpdateCount();
    }

    private static IEnumerable<string> EnumerateFolderInOrder(string root)
    {
        var result = new List<string>();

        void Walk(string dir)
        {
            string[] dirs = Array.Empty<string>();
            string[] files = Array.Empty<string>();

            try
            {
                dirs = Directory.GetDirectories(dir)
                    .OrderBy(x => System.IO.Path.GetFileName(x),
                        StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch { }

            try
            {
                files = Directory.GetFiles(dir)
                    .Where(f => Supported.Contains(System.IO.Path.GetExtension(f)))
                    .OrderBy(x => System.IO.Path.GetFileName(x),
                        StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch { }

            foreach (var d in dirs)
                Walk(d);

            result.AddRange(files);
        }

        Walk(root);
        return result;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var selected = QueueList.SelectedItems.Cast<QueueEntry>().ToList();

        foreach (var item in selected)
            _queue.Remove(item);

        UpdateCount();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _queue.Clear();
        UpdateCount();
    }

    private void UpdateCount()
    {
        QueueCount.Text = $"{_queue.Count} file(s) queued.";
    }

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_printing)
            return;

        if (_queue.Count == 0)
        {
            System.Windows.MessageBox.Show("Add files to the queue first.");
            return;
        }

        if (PrinterBox.SelectedItem is not string printer)
        {
            System.Windows.MessageBox.Show("No Windows printer is available.");
            return;
        }

        if (!int.TryParse(CopiesBox.Text, out int copies) ||
            copies < 1 || copies > 999)
        {
            System.Windows.MessageBox.Show("Copies must be between 1 and 999.");
            return;
        }

        var files = _queue.Select(x => x.Path).ToList();

        var paper = ((ComboBoxItem)PaperBox.SelectedItem)
            .Content?.ToString() ?? "A4";

        var orientation = ((ComboBoxItem)OrientationBox.SelectedItem)
            .Content?.ToString() ?? "Auto";

        var color = ((ComboBoxItem)ColorBox.SelectedItem)
            .Content?.ToString() ?? "Printer default";

        bool fit = FitBox.IsChecked == true;

        _printing = true;
        PrintButton.IsEnabled = false;

        Progress.Minimum = 0;
        Progress.Maximum = files.Count;
        Progress.Value = 0;

        var oldDefault = GetDefaultPrinterName();
        var errors = new List<string>();

        try
        {
            if (!SetDefaultPrinter(printer))
                throw new InvalidOperationException(
                    $"Windows could not set '{printer}' as the temporary default printer.");

            await Task.Run(() =>
            {
                OfficeBatchPrinter.Print(
                    files, copies, paper, orientation, color, fit,
                    (i, message) => Dispatcher.Invoke(() =>
                    {
                        Progress.Value = i;
                        StatusText.Text = message;
                    }),
                    errors);
            });
        }
        catch (Exception ex)
        {
            errors.Add("Batch error: " + ex.Message);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(oldDefault))
                SetDefaultPrinter(oldDefault);

            _printing = false;
            PrintButton.IsEnabled = true;
        }

        if (errors.Count == 0)
        {
            StatusText.Text = "All documents submitted to the Windows print queue.";

            System.Windows.MessageBox.Show(
                "All files were submitted to the selected printer.",
                "Batch complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            StatusText.Text = $"Finished with {errors.Count} issue(s).";

            System.Windows.MessageBox.Show(
                string.Join(Environment.NewLine + Environment.NewLine,
                    errors.Take(15)),
                "Batch finished with issues",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static string? GetDefaultPrinterName()
    {
        try
        {
            return new LocalPrintServer().DefaultPrintQueue?.Name;
        }
        catch
        {
            return null;
        }
    }
}

internal static class OfficeBatchPrinter
{
    public static void Print(
        List<string> files,
        int copies,
        string paper,
        string orientation,
        string color,
        bool fit,
        Action<int, string> progress,
        List<string> errors)
    {
        dynamic? word = null;
        dynamic? excel = null;

        try
        {
            word = CreateOffice("Word.Application");
            excel = CreateOffice("Excel.Application");

            word.Visible = false;
            word.DisplayAlerts = 0;

            excel.Visible = false;
            excel.DisplayAlerts = false;
            excel.AskToUpdateLinks = false;

            for (int i = 0; i < files.Count; i++)
            {
                string file = files[i];

                progress(i,
                    $"Printing {i + 1} of {files.Count}: {System.IO.Path.GetFileName(file)}");

                try
                {
                    string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();

                    if (ext is ".doc" or ".docx" or ".pdf")
                        PrintWordFile(word, file, copies, paper, orientation);

                    else if (ext is ".xls" or ".xlsx")
                        PrintExcelFile(excel, file, copies, paper, orientation);

                    else if (ext is ".jpg" or ".jpeg" or ".png")
                        PrintImageWithWord(word, file, copies, paper, orientation, fit);

                    else
                        throw new NotSupportedException("Unsupported file extension.");
                }
                catch (Exception ex)
                {
                    errors.Add($"{System.IO.Path.GetFileName(file)}: {ex.Message}");
                }

                progress(i + 1, $"Processed {i + 1} of {files.Count}");
            }
        }
        finally
        {
            CloseOffice(excel);
            CloseOffice(word);
        }
    }

    private static dynamic CreateOffice(string progId)
    {
        var type = Type.GetTypeFromProgID(progId, throwOnError: false);

        if (type == null)
            throw new InvalidOperationException(
                $"{progId} is not available. Check that Microsoft Office is installed.");

        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Could not start {progId}.");
    }

    private static void PrintWordFile(
        dynamic word, string file, int copies, string paper, string orientation)
    {
        dynamic doc = null!;

        try
        {
            doc = word.Documents.Open(file, false, true, false);

            ApplyWordPageSetup(doc, paper, orientation);

            doc.PrintOut(
                false, false, 0,
                Type.Missing, Type.Missing, Type.Missing,
                0, copies);

            doc.Close(0);
            doc = null;
        }
        finally
        {
            if (doc != null)
            {
                try { doc.Close(0); } catch { }
            }
        }
    }

    private static void PrintImageWithWord(
        dynamic word, string image, int copies,
        string paper, string orientation, bool fit)
    {
        dynamic doc = null!;

        try
        {
            doc = word.Documents.Add();

            ApplyWordPageSetup(doc, paper, orientation);

            dynamic range = doc.Range();
            dynamic inline = doc.InlineShapes.AddPicture(
                image, false, true, range);

            if (fit)
            {
                dynamic section = doc.Sections(1);

                double usableW =
                    Convert.ToDouble(section.PageSetup.PageWidth) -
                    Convert.ToDouble(section.PageSetup.LeftMargin) -
                    Convert.ToDouble(section.PageSetup.RightMargin);

                double usableH =
                    Convert.ToDouble(section.PageSetup.PageHeight) -
                    Convert.ToDouble(section.PageSetup.TopMargin) -
                    Convert.ToDouble(section.PageSetup.BottomMargin);

                inline.LockAspectRatio = -1;

                double scale = Math.Min(
                    usableW / Convert.ToDouble(inline.Width),
                    usableH / Convert.ToDouble(inline.Height));

                if (scale < 1.0)
                    inline.Width = Convert.ToDouble(inline.Width) * scale;
            }

            doc.PrintOut(
                false, false, 0,
                Type.Missing, Type.Missing, Type.Missing,
                0, copies);

            doc.Close(0);
            doc = null;
        }
        finally
        {
            if (doc != null)
            {
                try { doc.Close(0); } catch { }
            }
        }
    }

    private static void ApplyWordPageSetup(
        dynamic doc, string paper, string orientation)
    {
        foreach (dynamic section in doc.Sections)
        {
            dynamic setup = section.PageSetup;

            setup.PaperSize = PaperCode(paper);

            if (orientation == "Portrait")
                setup.Orientation = 0;
            else if (orientation == "Landscape")
                setup.Orientation = 1;
        }
    }

    private static void PrintExcelFile(
        dynamic excel, string file, int copies,
        string paper, string orientation)
    {
        dynamic book = null!;

        try
        {
            book = excel.Workbooks.Open(file, 0, true);

            foreach (dynamic sheet in book.Worksheets)
            {
                try
                {
                    dynamic setup = sheet.PageSetup;

                    setup.PaperSize = PaperCode(paper);

                    if (orientation == "Portrait")
                        setup.Orientation = 1;
                    else if (orientation == "Landscape")
                        setup.Orientation = 2;
                }
                catch { }
            }

            book.PrintOut(
                Type.Missing, Type.Missing, copies,
                false, Type.Missing, false,
                Type.Missing, Type.Missing);

            book.Close(false);
            book = null;
        }
        finally
        {
            if (book != null)
            {
                try { book.Close(false); } catch { }
            }
        }
    }

    private static int PaperCode(string paper) => paper switch
    {
        "Letter" => 1,
        "Legal" => 5,
        "A3" => 8,
        "A5" => 11,
        _ => 9
    };

    private static void CloseOffice(dynamic? app)
    {
        if (app == null)
            return;

        try { app.Quit(); } catch { }
        try { Marshal.FinalReleaseComObject(app); } catch { }
    }
}
