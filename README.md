# Batch Print Native for Windows — prototype source

## Design

This version uses a native WPF desktop interface and Microsoft Office automation:
- Word handles DOC, DOCX and PDF (Word imports/converts PDF when opening it).
- Excel handles XLS and XLSX.
- Word lays out and prints JPG/JPEG/PNG images.
- Windows Print Spooler manages the selected printer.
- The publish script creates a self-contained, single-file, x64 Windows executable with the .NET runtime bundled.

## Runtime requirements on the target PC

- Windows 10/11 x64.
- Microsoft Word and Excel desktop applications installed and activated.
- A Windows printer and its driver installed.

No Python, LibreOffice, SumatraPDF or separate .NET runtime is required on the target PC. Microsoft Office is a required runtime dependency because the application uses its installed Word/Excel engines for faithful document rendering. This is intentional and matches the supplied environment.

## Build

A Windows build machine needs the .NET 8 SDK. This is a developer/build-time requirement only; the published EXE includes the .NET runtime.

1. Extract the project.
2. On a Windows x64 machine with the .NET 8 SDK, run `BUILD-EXE-WINDOWS.bat`.
3. The output is `publish\BatchPrint.exe`.
4. Copy that EXE to the target PC and run it.

The current authoring environment cannot compile/test a Windows WPF executable, so the project is source-complete but the EXE must be published on Windows.

## Current functionality

- Add individual files.
- Add folders recursively.
- Drag and drop files/folders.
- Supported: PDF, DOC, DOCX, XLS, XLSX, JPG, JPEG, PNG.
- Folder traversal is deterministic: alphabetical subfolders are traversed first, then files in the current folder alphabetically.
- Duplicate paths are ignored.
- Shared printer, copies, paper size and orientation.
- Basic image-to-page fitting.
- Sequential processing and per-file error summary.
- Restores the previous Windows default printer after the batch.

## Important prototype limitations

- To route printing, the app temporarily changes the Windows default printer to the selected printer and restores it afterward. Do not run two print batches simultaneously.
- The printer's driver controls colour/grayscale and other device-specific options. The colour selector is shown for the next implementation stage but is not yet applied to Office jobs.
- PDF is opened in Microsoft Word. Word may prompt or require conversion for certain PDFs; scanned PDFs and complex layouts may not reproduce identically to a dedicated PDF reader.
- Excel uses the workbook's existing print area and scaling. This prototype sets paper size and orientation but does not force every sheet to one page.
- Microsoft Office may display first-run, activation, protected-view, macro or conversion dialogs depending on local policy and document content. Close such prompts before continuing.
- Office desktop automation is designed for an interactive logged-in desktop session, not a Windows service.
- This is an initial source prototype, not a production-certified application. Test with sample files before sending large batches.
