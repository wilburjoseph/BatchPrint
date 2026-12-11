# Batch Print Native — Cloud Build Package

This package includes a GitHub Actions workflow to compile the Windows executable on a hosted Windows build machine. You do not need to install the .NET SDK on your own PC.

## What the final EXE requires

- Windows 10/11 x64.
- Microsoft Word and Excel desktop applications installed and activated.
- A printer and its Windows driver installed.

The EXE bundles the .NET runtime. It does not bundle Microsoft Office; Word and Excel are used as the document rendering engines.

## Build in GitHub (no local SDK installation)

1. Sign in to GitHub or create a free account at https://github.com.
2. Create a new repository. A private repository is fine.
3. On the repository page, choose **Add file → Upload files**.
4. Open the extracted `BatchPrintNative` project folder on your PC.
5. Upload the contents of that folder, including:
   - the `BatchPrintNative` folder
   - the `.github` folder (important: it contains the build workflow)
   - `BUILD-EXE-WINDOWS.bat`
   - `README.md`
6. Commit the uploaded files to the `main` branch.
7. Open the repository's **Actions** tab.
8. Select **Build Batch Print for Windows** from the left side.
9. If it has not started automatically, choose **Run workflow → Run workflow**.
10. Wait for the run to finish with a green check mark.
11. Open the completed workflow run. Under **Artifacts**, download `BatchPrint-Windows-x64`.
12. Extract the downloaded artifact. It contains `BatchPrint.exe`.

## Important

- The cloud workflow builds the EXE; it does not run or test printing against your local printer.
- GitHub's hosted build machine does not have your Microsoft Office installation or printer. The app must be tested on your own Windows PC.
- The current source is a prototype. Test first with a small batch and ordinary sample files.
- Do not upload confidential customer documents. Only upload the application source code.
- The workflow uses GitHub-hosted Windows runners and GitHub Actions artifact storage. GitHub account limits and availability apply.
