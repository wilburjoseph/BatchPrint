
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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
    private static readonly HashSet<string> Supported =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx",
            ".jpg", ".jpeg", ".png"
        };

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
            var printers =
                System.Drawing.Printing.PrinterSettings.InstalledPrinters;

            foreach (string printerName in printers)
            {
                if (!string.IsNullOrWhiteSpace(printerName))
                    PrinterBox.Items.Add(printerName);
            }

            var defaultPrinter =
                new System.Drawing.Printing.PrinterSettings().PrinterName;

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

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true,
            Filter =
                "Supported files|*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.jpg;*.jpeg;*.png|All files|*.*"
        };

        if (dlg.ShowDialog() == true)
            AddPaths(dlg.FileNames);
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

    private void Queue_DragOver(
        object sender,
        System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(
            System.Windows.DataFormats.FileDrop)
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
    }

    private void Queue_Drop(
        object sender,
        System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(
            System.Windows.DataFormats.FileDrop) is string[] paths)
        {
            AddPaths(paths);
        }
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
                     Supported.Contains(
                         System.IO.Path.GetExtension(raw)) &&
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
                    .OrderBy(
                        x => System.IO.Path.GetFileName(x),
                        StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch { }

            try
            {
                files = Directory.GetFiles(dir)
                    .Where(f => Supported.Contains(
                        System.IO.Path.GetExtension(f)))
                    .OrderBy(
                        x => System.IO.Path.GetFileName(x),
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
        var selected = QueueList.SelectedItems
            .Cast<QueueEntry>().ToList();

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

        string paper =
            ((ComboBoxItem)PaperBox.SelectedItem).Content?.ToString()
            ?? "A4";

        string orientation =
            ((ComboBoxItem)OrientationBox.SelectedItem).Content?.ToString()
            ?? "Auto";

        string color =
            ((ComboBoxItem)ColorBox.SelectedItem).Content?.ToString()
            ?? "Printer default";

        string officeEngine =
            ((ComboBoxItem)OfficeEngineBox.SelectedItem).Content?.ToString()
            ?? "Automatic";

        bool fit = FitBox.IsChecked == true;

        _printing = true;
        PrintButton.IsEnabled = false;

        Progress.Minimum = 0;
        Progress.Maximum = files.Count;
        Progress.Value = 0;

        string? oldDefault = GetDefaultPrinterName();
        var errors = new List<string>();

        try
        {
            if (!SetDefaultPrinter(printer))
            {
                throw new InvalidOperationException(
                    $"Windows could not set '{printer}' as the temporary default printer.");
            }

            await RunOnStaAsync(() =>
            {
                for (int i = 0; i < files.Count; i++)
                {
                    string file = files[i];

                    Dispatcher.Invoke(() =>
                    {
                        Progress.Value = i;
                        StatusText.Text =
                            $"Printing {i + 1} of {files.Count}: " +
                            System.IO.Path.GetFileName(file);
                    });

                    try
                    {
                        string ext =
                            System.IO.Path.GetExtension(file).ToLowerInvariant();

                        if (ext == ".pdf")
                        {
                            BatchPrintEngine.PrintPdf(
                                file, printer, copies, paper,
                                orientation, color);
                        }
                        else if (ext is ".jpg" or ".jpeg" or ".png")
                        {
                            BatchPrintEngine.PrintImage(
                                file, printer, copies, paper,
                                orientation, color, fit);
                        }
                        else if (ext is ".doc" or ".docx")
                        {
                            OfficeBatchPrinter.PrintWordFile(
                                file, printer, copies, paper,
                                orientation, officeEngine);
                        }
                        else if (ext is ".xls" or ".xlsx")
                        {
                            OfficeBatchPrinter.PrintExcelFile(
                                file, printer, copies, paper,
                                orientation, officeEngine, fit);
                        }
                        else
                        {
                            throw new NotSupportedException(
                                "Unsupported file extension.");
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add(
                            $"{System.IO.Path.GetFileName(file)}: {ex.Message}");
                    }

                    int completed = i + 1;

                    Dispatcher.Invoke(() =>
                    {
                        Progress.Value = completed;
                        StatusText.Text =
                            $"Processed {completed} of {files.Count}";
                    });
                }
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
            StatusText.Text =
                "All documents submitted to the Windows print queue.";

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
                string.Join(
                    Environment.NewLine + Environment.NewLine,
                    errors.Take(15)),
                "Batch finished with issues",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static Task RunOnStaAsync(Action action)
    {
        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.SetResult(true);
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });

        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return completion.Task;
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
    public static void PrintWordFile(
        string file,
        string printer,
        int copies,
        string paper,
        string orientation,
        string engine)
    {
        dynamic? app = null;
        dynamic? doc = null;

        try
        {
            app = CreateOffice("Word", engine);

            app.Visible = false;
            app.DisplayAlerts = 0;

            doc = app.Documents.Open(file, false, true, false);

            doc.Application.ActivePrinter = printer;

            foreach (dynamic section in doc.Sections)
            {
                dynamic setup = section.PageSetup;

                setup.PaperSize = PaperCode(paper);

                if (orientation == "Portrait")
                    setup.Orientation = 0;
                else if (orientation == "Landscape")
                    setup.Orientation = 1;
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
                ReleaseCom(doc);
            }

            CloseOffice(app);
        }
    }

    public static void PrintExcelFile(
        string file,
        string printer,
        int copies,
        string paper,
        string orientation,
        string engine,
        bool fit)
    {
        dynamic? app = null;
        dynamic? book = null;

        try
        {
            app = CreateOffice("Excel", engine);

            app.Visible = false;
            app.DisplayAlerts = false;
            app.AskToUpdateLinks = false;

            app.ActivePrinter = printer;

            book = app.Workbooks.Open(file, 0, true);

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

                    if (fit)
                    {
                        setup.Zoom = false;
                        setup.FitToPagesWide = 1;
                        setup.FitToPagesTall = 0;
                    }

                    setup.BlackAndWhite = false;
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
                ReleaseCom(book);
            }

            CloseOffice(app);
        }
    }

    private static dynamic CreateOffice(string type, string engine)
    {
        string microsoftProgId =
            type == "Word" ? "Word.Application" : "Excel.Application";

        string wpsProgId =
            type == "Word" ? "KWPS.Application" : "KET.Application";

        if (engine == "Microsoft Office")
        {
            dynamic app = CreateCom(microsoftProgId);

            if (IsWps(app))
            {
                CloseOffice(app);
                throw new InvalidOperationException(
                    "Microsoft Office was selected, but the registered " +
                    "application is WPS Office. Select WPS Office or Automatic.");
            }

            return app;
        }

        if (engine == "WPS Office")
        {
            try
            {
                return CreateCom(wpsProgId);
            }
            catch
            {
                dynamic app = CreateCom(microsoftProgId);

                if (!IsWps(app))
                {
                    CloseOffice(app);
                    throw new InvalidOperationException(
                        "WPS Office could not be identified. Check that WPS Office is installed.");
                }

                return app;
            }
        }

        // Automatic: prefer Microsoft Office, otherwise use WPS.
        try
        {
            dynamic app = CreateCom(microsoftProgId);

            if (!IsWps(app))
                return app;

            return app;
        }
        catch
        {
            return CreateCom(wpsProgId);
        }
    }

    private static dynamic CreateCom(string progId)
    {
        var type = Type.GetTypeFromProgID(progId, false);

        if (type == null)
        {
            throw new InvalidOperationException(
                $"{progId} is not registered on this PC.");
        }

        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException(
                $"Could not start {progId}.");
    }

    private static bool IsWps(dynamic app)
    {
        try
        {
            string path = Convert.ToString(app.Path) ?? "";

            return path.Contains("Kingsoft",
                       StringComparison.OrdinalIgnoreCase)
                || path.Contains("WPS Office",
                       StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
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
        ReleaseCom(app);
    }

    private static void ReleaseCom(object? value)
    {
        if (value == null)
            return;

        try
        {
            if (Marshal.IsComObject(value))
                Marshal.FinalReleaseComObject(value);
        }
        catch { }
    }
}
