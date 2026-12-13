# AutoSheetData

AutoSheetData is a Unity Editor module that turns **Google Sheets (public)** or **local Excel (`.xlsx`)** files into strongly typed ScriptableObject collection assets.

- Per sheet:
  - Automatically detects column headers and infers column types (`int`, `float`, `string`) by scanning **all** non-empty rows in each column.
  - Supports strongly typed **`Enum`** columns — either auto-generating a new C# enum from the column's distinct values or mapping to an already-existing C# enum.
  - Supports adding and editing columns individually and manually per sheet.
  - Generates a typed row class, optional enum types, and a ScriptableObject collection inside a dedicated folder next to the config asset.
- Config Editor productivity:
  - Minimize/maximize individual sheets to easily navigate configs with many sheets and columns.
  - **Collapse All** / **Expand All** buttons in the Sheets toolbar.
- **Sync** button fetches the latest data and repopulates collections.
- Uses Google’s public CSV endpoint (no API key, no OAuth) or reads local `.xlsx` files directly without external dependencies.

---

## Requirements

- Unity 2021.3 or newer.
- For **Google Sheets**: Your spreadsheet must be public (*Anyone with the link can view*).
  - Sheet data is fetched via the public CSV endpoint:
    - `https://docs.google.com/spreadsheets/d/{SPREADSHEET_ID}/gviz/tq?tqx=out:csv&sheet={SHEET_NAME}`
- For **Local Excel**: Select a `.xlsx` file accessible from your Unity project.

---

## First-time Setup

- Open the config window:
  - `Ared > AutoSheetData > Open Config`, or
  - Create the `SpreadsheetConfig` asset manually (`Create > AutoSheetData > Spreadsheet Config`).
- If no config exists, the window will create one at:
  - `Assets/AutoAssetData/SpreadsheetConfig.asset`

---

## Sheet Structure

To ensure predictable code generation and reliable parsing, structure each sheet as follows:

- **Row 1**: Column titles (headers)
  - Every column should have a non-empty header.
  - Headers become field names (sanitized) in the generated row class.

- **Rows 2…N**: Data rows
  - Each row represents one record.
  - Cells may be blank, but when non-empty they must conform to the column’s data type.

- **Supported column data types**:
  - `string`: any non-numeric text.
  - `int`: whole numbers (e.g., `0`, `42`, `-7`). No thousands separators.
  - `float`: decimal numbers (e.g., `3.14`, `-0.5`, `1e-3`). Decimal comma is normalized to a dot.
  - `Enum`: discrete string values mapped to either a newly generated C# enum or an existing C# enum in your project.

- **Full-column type inference**:
  - AutoSheetData scans **all non-empty cells** in each column to infer its type (rather than only the first row):
    - If **any** cell is non-numeric → `string`
    - Else if **any** cell is a decimal/floating-point number → `float`
    - Else if all non-empty cells are integers → `int`
    - Empty columns fall back to `string`
  - This prevents Google Sheets' automatic stripping of trailing decimals (e.g. `2.0` → `2` on row 1) from misclassifying a `float` column as `int` as long as at least one row contains a decimal value.
  - You can override any inferred type in the config’s Columns list at any time.

- **Best practices**:
  - Avoid mixed types within the same column (e.g., mixing `10` and `ten`).
  - Do not use merged cells.
  - Keep data atomic (no lists inside a single cell).

Valid example ✅

| Name | Rarity | Damage | Weight |
|------|--------|--------|--------|
| Sword | Common | 25 | 2 |
| Axe | Rare | 40 | 3.2 |
| Bow | Epic | 15 | 1.1 |

*(In the example above, `Weight` is correctly inferred as `float` even though row 1 is `2`, and `Rarity` can be switched to `Enum`.)*

Invalid example (mixed types in Damage column) ❌

| Name  | Damage | Weight |
|-------|--------|--------|
| Sword | 25     | 2.5    |
| Axe   | heavy  | 3.2    |
| Bow   | 15     | 1.1    |

---

## Enum Column Type

When you set a column's type to **`Enum`**, AutoSheetData provides two modes:

### 1) Generate New (`GenerateNew`)
- Automatically scans the column and detects all distinct non-empty values across the sheet (triggered automatically when switching to `Enum`, via **Detect Values**, via **Load/Refresh Columns**, or automatically on **Generate Data** if empty).
- Customize the generated C# enum name via **Enum Name** (defaults to `E<SheetName><ColumnName>`, e.g., `EWeaponsRarity`).
- Expand **Distinct Values** to inspect, edit, remove, or manually add (`+ Value`) enum values.
- Clicking **Generate Data** generates `<EnumName>.cs` inside `<ConfigFolder>/<SheetName>/Generated/` under your configured namespace and uses that enum type in `<SheetName>Row`.

### 2) Use Existing (`UseExisting`)
- Maps the column directly to an already-existing runtime C# enum in your project or packages.
- Click **Select...** to open a searchable picker of runtime C# enums (or enter the enum's full type name manually).
  - Editor-only enums are automatically excluded so generated runtime row classes always compile cleanly for builds.
- During **Sync**, cell values are matched to the target enum using exact case-insensitive matching, sanitized identifier matching (e.g., `"Ice Magic"` → `IceMagic`), normalized alphanumeric matching (e.g., `"main-menu"` ↔ `MAIN_MENU`), or defined integer values.

---

## Config Editor Features

- **Minimize / Maximize Sheets**: Click the `▶` / `▼` toggle button next to any sheet (or click a minimized sheet's title bar) to collapse or expand its details. Minimized sheets show their name and column count on a single compact line.
- **Collapse All / Expand All**: Use the **Collapse All** and **Expand All** buttons in the Sheets toolbar to quickly manage configurations with many sheets.
- **Manual Column Management (`+ Add Column`)**:
  - Click **+ Add Column** inside any sheet to add a new column individually without re-fetching or resetting existing column types.
  - Edit column names directly inline to match newly added headers in your origin sheet, pick their type (`String`, `Int`, `Float`, or `Enum`), then click **Generate Data** and **Sync**.
  - Clicking **Load/Refresh Columns** preserves existing `Enum` column configurations and refreshes detected values for `GenerateNew` enums.

---

## Workflow

1) **Select Data Source**:
   - **Google Sheets**: Paste the full Google Sheets URL into **Public URL** and click **Parse** (the Spreadsheet ID is extracted automatically), or paste the ID directly.
   - **Excel**: Select a local `.xlsx` file using **Excel File**.

2) **Add Sheets**:
   - Click **+ Add Sheet** and enter the exact sheet tab name (case-sensitive as in Google Sheets), or click **Load Sheets from Excel** when using an Excel source.

3) **Load or Edit Columns**:
   - Click **Load/Refresh Columns** per sheet to fetch headers and auto-detect column types across all non-empty rows.
   - Override any column's type as needed (including switching string-like categorical columns to **`Enum`**).
   - Use **+ Add Column** to manually add newly introduced columns to already-configured sheets.

4) **Generate Data**:
   - Click **Generate Data**.
   - The module will:
     - Generate any new C# enum files for `Enum` (`GenerateNew`) columns
     - Generate a row class: `[SheetName]Row`
     - Generate a collection class: `[SheetName]Collection : DataCollection<[SheetName]Row>`
     - Write files into `<ConfigFolder>/<SheetName>/Generated`
   - Unity will compile automatically.

5) **Create Collections**:
   - Click **Create Collections** to create ScriptableObject assets for collections if they don’t exist.
   - Assets are created at:
     - `<ConfigFolder>/<SheetName>/[SheetName]Collection.asset`
   - Optionally, enable **Auto Create Collections** in the config so they’re created automatically after compilation.

6) **Sync**:
   - Click **Sync** to fetch data and populate the collection assets.
   - Items are stored in the `Items` list on each collection asset.
   - Access items via `GetItems()` or `Items`.

---

## Naming and Sanitization

- Class, enum, and field names are derived from sheet names, headers, and distinct enum values.
- Invalid C# identifier characters are removed or replaced with `_` (and leading digits or C# keywords are prefixed with `_`).
- Duplicate field names are deduplicated with numeric suffixes (`_1`, `_2`, ...).
- Naming conventions:
  - Class names: `PascalCase` + suffix `Row` / `Collection`
  - Generated enum names: `E<SheetName><ColumnName>` by default (editable)
  - Field names: `camelCase`

---

## CSV & Type Rules

- The first row of each sheet is treated as column headers.
- Types are auto-detected across all non-empty rows per column and can be overridden manually:
  - **Int**: `int.TryParse(...)` (when every non-empty value in the column is an integer)
  - **Float**: `float.TryParse(...)` using invariant culture; comma decimals are normalized to dot (chosen if any non-empty numeric value is a float)
  - **String**: fallback when any cell is non-numeric or the column is empty
  - **Enum**: manually selected; generates a new enum from distinct column values or maps to an existing runtime C# enum

---

## Project Structure

- Config asset (default): `Assets/AutoAssetData/SpreadsheetConfig.asset`
- Per-sheet folders (next to the config asset):
  - `<ConfigFolder>/<SheetName>/Generated/` (generated row class, collection class, and generated enum C# files)
  - `<ConfigFolder>/<SheetName>/` (data collection `.asset`)

---

## Tips

- **Google Sheets** must be public:
  - In Google Sheets: *Share > General access > “Anyone with the link” = Viewer*
- Ensure Sheet names in the config match the tab names exactly.
- If you rename a sheet, re-generate types; existing assets are not auto-moved.
- When adding a new column to an already-generated sheet, you can either click **+ Add Column** to add it manually or click **Load/Refresh Columns**, then click **Generate Data** and **Sync**.
- To share a generated enum across multiple sheets, generate it from the first sheet and set the other sheets' columns to `Enum` → `Use Existing` pointing to that enum.

---

## Known Limitations

- Only public Google Spreadsheets are supported out of the box (no OAuth/API Key).
- Supported column types are `string`, `int`, `float`, and `Enum`.
- If every single row in a Google Sheets float column is a whole number (e.g. `1`, `2`, `3`), Google Sheets strips `.0` so type inference will detect `int`; override the column type to `Float` manually in that case.
- Special characters in sheet, header, and enum value names are sanitized for code generation.

---

## Troubleshooting

- **“Empty CSV” or “not found”**:
  - Confirm the spreadsheet is public.
  - Confirm the Sheet Name matches the tab name exactly.
- **“Types not compiled”**:
  - Wait for Unity to finish compilation after clicking **Generate Data**.
  - Ensure the generated files exist under `<ConfigFolder>/<SheetName>/Generated`.
- **Enum type not found / Sync warning on enum column**:
  - For `Use Existing`, verify the enum is public and in a runtime (non-Editor) assembly, or re-pick it with **Select...**.
  - If you recently changed a column's type or added new values to a `Generate New` enum, click **Detect Values** (if needed), then **Generate Data**, wait for compilation, and **Sync** again.
- **Data parsing looks wrong**:
  - Check the inferred column types and override if needed.
  - Ensure decimals use dot or can be normalized from comma.

