# Graphify for ParSulfite

Graphify maps source files, types, methods, and their relationships into a local
knowledge graph. This checkout uses `graphifyy==0.9.96` in `.graphify-venv`.
The command is named `graphify` even though the Python package has two y's.

## Run from PowerShell

Start in the repository root. Activation of the Python environment is optional;
these commands call its executable directly.

```powershell
$env:PYTHONUTF8 = '1'

# Build or refresh the structural graph, with no model API calls.
.\.graphify-venv\Scripts\graphify.exe extract . --code-only --no-cluster --max-workers 2
.\.graphify-venv\Scripts\graphify.exe cluster-only . --no-label
.\.graphify-venv\Scripts\graphify.exe export html

# Inspect a specific class in the generated graph.
.\.graphify-venv\Scripts\graphify.exe explain "Dashboard/ParSulfiteDashboard/Services/PdfExportService.cs::PdfExportService"
.\.graphify-venv\Scripts\graphify.exe explain "Dashboard/ParSulfiteDashboard/Models/TagSheetSpec.cs::TagSheetSpec"
.\.graphify-venv\Scripts\graphify.exe explain "Dashboard/ParSulfiteDashboard/Services/RunHistoryStore.cs::RunHistoryStore"

# Retrieve evidence for a broader question.
.\.graphify-venv\Scripts\graphify.exe query "How are tags printed?"

# Explore the map in your default browser.
Start-Process .\graphify-out\graph.html
```

Check the extraction summary for errors before relying on the graph. Run the
build commands again after changing source files. `--no-label` prevents optional
model-based community naming; community names may therefore be generic.

The output directory contains `graph.json`, `GRAPH_REPORT.md`, and `graph.html`.
Both the environment and generated output are excluded from Git. The
`.graphifyignore` file excludes build products, artwork, and local tooling.

## Useful questions for this codebase

- How does tag creation reach PDF export and printing?
- What uses `TagSheetSpec.NumberForCell`?
- Where is run history saved and read?
- Which concepts exist in both Dashboard and the standalone TagMaker?

The two applications contain repeated class names. If `query`, `explain`, or
`path` reports an ambiguous name, use `path/to/file.cs::ClassName` or the exact
node ID it lists for the intended app.
Queries return source evidence for interpretation; they are not a complete
runtime trace or proof that a proposed change is safe. Check the referenced
C# and XAML, especially event wiring, binding, reflection, and printing behavior.

## Recreate the local environment

Python 3.10 or newer is required. This setup was created with Python 3.12.

```powershell
python -m venv .graphify-venv
.\.graphify-venv\Scripts\python.exe -m pip install graphifyy==0.9.96
```

This is a local CLI setup. No global assistant skill, automatic Git hooks, or
hosted Graphify workspace was configured. Documents and media are skipped by
the code-only build; enabling semantic extraction is a separate choice of
model/backend and data scope.

## First-run verification

The initial scan indexed 52 code/project files. The clustered graph contains
1,178 nodes and 2,511 edges, including nodes from C#, XAML, project files, and
solutions. An exact `explain` query verified the reference from the dashboard's
`TagMakerView` to its `PdfExportService` and located the service's export,
rasterization, PDF construction, and compression methods. These counts are a
snapshot and will change as the project changes.

References: [Graphify repository](https://github.com/Graphify-Labs/graphify),
[local workflow](https://docs.graphify.com/guides/local-development),
[CLI extraction](https://docs.graphify.com/reference/extract).
