using System.Globalization;
using ClosedXML.Excel;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Products.Catalog;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Units;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Import;

/// <summary>
/// ERP module 06 step 4 — the first product list from an Excel workbook.
/// <list type="bullet">
/// <item>The Products sheet has a row per product; the base unit's prices sit on it. The Units sheet adds more units and packings
///       ("Box = 12 Dozen") by SKU.</item>
/// <item>Every row goes through the same checks as the product form. The preview saves nothing; the import re-reads the file and
///       creates every new product in one transaction, or none.</item>
/// <item>A SKU that already exists is left alone, so the same file can be uploaded again after fixing some rows.</item>
/// <item>Categories ("Finished goods › Valves") and families that do not exist yet are created.</item>
/// </list>
/// </summary>
public sealed class ProductImportService(
    AppDbContext db, ITenantContext tenant, UnitService unitService, ProductService products, IAuditLogger audit, IClock clock)
{
    public const int MaxRows = 2000;
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string ProductsSheet = "Products";
    private const string UnitsSheet = "Units";
    private static readonly char[] PathSeparators = ['›', '>'];
    private static readonly char[] ListSeparators = [',', ';', '\n'];

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // Column keys: the header text, lower-cased, without "*", and its other spellings.
    private static readonly (string Key, string Header, string[] Aliases, bool Required)[] ProductColumns =
    [
        ("sku", "SKU *", ["code", "item code", "product code"], true),
        ("name", "Name *", ["product name", "product"], true),
        ("nameur", "Urdu name", ["name (urdu)", "name urdu"], false),
        ("type", "Type *", ["product type"], true),
        ("category", "Category", [], false),
        ("family", "Family", [], false),
        ("baseunit", "Base unit *", ["stock unit", "unit", "base (stock) unit"], true),
        ("weight", "Weight per piece (g)", ["weight per piece", "weight (g)", "weight"], false),
        ("cost", "Cost rate", ["cost"], false),
        ("retail", "Retail price", ["retail"], false),
        ("wholesale", "Wholesale price", ["wholesale"], false),
        ("dealer", "Dealer price", ["dealer"], false),
        ("reorder", "Reorder level", [], false),
        ("batch", "Batch tracked", ["batch"], false),
        ("branches", "Branches", ["branch"], false),
        ("attributes", "Attributes", [], false),
        ("notes", "Notes", [], false),
        ("active", "Active", [], false),
    ];

    private static readonly (string Key, string Header, string[] Aliases, bool Required)[] UnitColumns =
    [
        ("sku", "SKU *", ["code", "item code", "product code"], true),
        ("unit", "Unit or packing *", ["unit", "packing", "unit / packing"], true),
        ("qty", "Qty", ["contains", "1 of it ="], false),
        ("of", "Of", ["of unit", "of (unit or packing)"], false),
        ("retail", "Retail price", ["retail"], false),
        ("wholesale", "Wholesale price", ["wholesale"], false),
        ("dealer", "Dealer price", ["dealer"], false),
        ("purchase", "Default purchase", ["purchase default"], false),
        ("sale", "Default sale", ["sale default"], false),
    ];

    // ------------------------------------------------------------------ template

    /// <summary>An empty workbook with the two sheets, a Help sheet and the company's lists (units, categories, families, branches).</summary>
    public async Task<byte[]> TemplateAsync(CancellationToken ct = default)
    {
        await unitService.EnsureDefaultsAsync(ct);   // a company that never opened Units of measure still gets the standard set
        var units = await db.MeasureUnits.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.Group).ThenBy(u => u.GroupFactor).ToListAsync(ct);
        var categories = await CategoryPathsAsync(ct);
        var families = await db.ProductFamilies.AsNoTracking().OrderBy(f => f.Name).Select(f => f.Name).ToListAsync(ct);
        var branchRows = await db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Code).Select(b => new { b.Code, b.Name }).ToListAsync(ct);

        using var wb = new XLWorkbook();
        var ps = wb.AddWorksheet(ProductsSheet);
        var us = wb.AddWorksheet(UnitsSheet);
        var help = wb.AddWorksheet("Help");
        var lists = wb.AddWorksheet("Lists");

        Header(ps, ProductColumns.Select(c => c.Header).ToArray());
        Header(us, UnitColumns.Select(c => c.Header).ToArray());

        // Lists, for the drop-downs and to look up names.
        Header(lists, ["Types", "Units", "Unit names", "Categories", "Families", "Branches", "Yes / No"]);
        var types = Enum.GetNames<ProductType>();
        Column(lists, 1, types);
        Column(lists, 2, units.Select(u => u.Code));
        Column(lists, 3, units.Select(u => $"{u.Name} ({u.Group})"));
        Column(lists, 4, categories.Select(c => c.Path));
        Column(lists, 5, families);
        Column(lists, 6, branchRows.Select(b => $"{b.Code} — {b.Name}"));
        Column(lists, 7, ["Yes", "No"]);
        lists.Columns().AdjustToContents(8.0, 60.0);

        var last = MaxRows + 1;
        DropDown(ps, ProductColumns, "type", last, lists.Range(2, 1, 1 + types.Length, 1));
        if (units.Count > 0) DropDown(ps, ProductColumns, "baseunit", last, lists.Range(2, 2, 1 + units.Count, 2));
        foreach (var key in new[] { "batch", "active" }) DropDown(ps, ProductColumns, key, last, lists.Range(2, 7, 3, 7));
        foreach (var key in new[] { "purchase", "sale" }) DropDown(us, UnitColumns, key, last, lists.Range(2, 7, 3, 7));

        Help(help);
        ps.SetTabActive();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Header(IXLWorksheet ws, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        var row = ws.Range(1, 1, 1, headers.Length);
        row.Style.Font.Bold = true;
        row.Style.Fill.BackgroundColor = XLColor.FromHtml("#F2EFE8");
        ws.SheetView.FreezeRows(1);
        ws.Columns(1, headers.Length).Width = 16;
    }

    private static void Column(IXLWorksheet ws, int col, IEnumerable<string> values)
    {
        var r = 2;
        foreach (var v in values) ws.Cell(r++, col).Value = v;
    }

    private static void DropDown(IXLWorksheet ws, (string Key, string Header, string[] Aliases, bool Required)[] columns, string key, int lastRow, IXLRange source)
    {
        var col = Array.FindIndex(columns, c => c.Key == key) + 1;
        var dv = ws.Range(2, col, lastRow, col).CreateDataValidation();
        dv.List(source, true);
        dv.IgnoreBlanks = true;
        dv.ShowErrorMessage = false;   // a drop-down to help, not a lock: the import checks every value
    }

    private static void Help(IXLWorksheet ws)
    {
        string[][] rows =
        [
            ["Sheet / column", "What to enter", "Example"],
            ["Products", "One row per product. Rows whose SKU already exists are left alone.", ""],
            ["SKU *", "The product's own code, unique.", "MM-H-050"],
            ["Name *", "Unique name.", "Mora mechanism heavy 1/2\""],
            ["Urdu name", "Optional.", ""],
            ["Type *", "Raw, Consumable, SemiFinished, Finished, Scrap or Trading (see Lists).", "Finished"],
            ["Category", "A category path, levels joined by ›  or  >. Missing categories are created.", "Finished goods > Mora mechanisms"],
            ["Family", "Optional. A missing family is created under the row's category.", "Mora mechanism heavy"],
            ["Base unit *", "The stock unit's code from Units of measure (see Lists).", "Pcs"],
            ["Weight per piece (g)", "Needed to use KG with a piece product.", "38"],
            ["Cost rate", "Cost of one base unit, until purchases keep it.", "55"],
            ["Retail / Wholesale / Dealer price", "Prices of one base unit.", "120"],
            ["Reorder level", "In the base unit.", "500"],
            ["Batch tracked / Active", "Yes or No. Empty: not batch tracked, active.", "No"],
            ["Branches", "Branch codes or names, separated by commas. Empty: every branch.", "HO, B2"],
            ["Attributes", "name = value, separated by semicolons.", "Size = 1/2\"; Finish = Chrome"],
            ["Notes", "Optional.", ""],
            ["", "", ""],
            ["Units", "More units and packings of a product, one per row, in order. The base unit is on the Products sheet.", ""],
            ["SKU *", "The product's SKU on the Products sheet.", "MM-H-050"],
            ["Unit or packing *", "A unit of measure (Dozen, Gross, KG) or the name of the product's own packing.", "Box"],
            ["Qty / Of", "A packing: how many of which unit or packing above it. A unit: only to change its size for this product.", "12 / Dozen"],
            ["Retail / Wholesale / Dealer price", "Price of one of this unit. Empty: base price × size.", "1400"],
            ["Default purchase / Default sale", "Yes on at most one row each. None: the base unit.", "Yes"],
        ];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 1, c + 1).Value = rows[r][c];
        ws.Row(1).Style.Font.Bold = true;
        ws.Cell(2, 1).Style.Font.Bold = true;
        ws.Cell(19, 1).Style.Font.Bold = true;
        ws.Column(1).Width = 32;
        ws.Column(2).Width = 90;
        ws.Column(3).Width = 34;
    }

    // ------------------------------------------------------------------ preview and import

    public async Task<ImportPreview> PreviewAsync(Stream file, CancellationToken ct = default) => (await AnalyseAsync(file, ct)).Preview;

    /// <summary>Creates the new products of the file, with their new categories and families, in one go; 400 while any row has a problem.</summary>
    public async Task<ImportResult> ImportAsync(Stream file, string? fileName, CancellationToken ct = default)
    {
        var (result, created, categories, families) = await db.InTransactionAsync(async () =>
        {
            var a = await AnalyseAsync(file, ct);
            if (a.Preview.FileErrors.Count > 0 || a.Preview.Invalid > 0)
                throw ProblemException.BadRequest(ProductErrors.ImportRowsInvalid, "Some rows have problems. Fix them in the file and upload it again.");
            if (a.Preview.Ready == 0)
                throw ProblemException.BadRequest(ProductErrors.ImportRowsInvalid, "There are no new products in this file.");

            var now = clock.UtcNow;
            var categoryIds = new Dictionary<string, Guid>(a.CategoryIds, StringComparer.OrdinalIgnoreCase);
            foreach (var path in a.Preview.NewCategories)   // parents come first: each path is listed after its own parent
            {
                var cut = path.LastIndexOf(CatalogService.PathSeparator, StringComparison.Ordinal);
                var category = new ProductCategory
                {
                    Id = Uuid.New(), ParentId = cut < 0 ? null : categoryIds[path[..cut]], Name = cut < 0 ? path : path[(cut + CatalogService.PathSeparator.Length)..],
                    IsActive = true, CreatedAt = now, CreatedByUserId = ActorId,
                };
                db.ProductCategories.Add(category);
                categoryIds[path] = category.Id;
            }
            var familyIds = new Dictionary<string, Guid>(a.FamilyIds, StringComparer.OrdinalIgnoreCase);
            foreach (var name in a.Preview.NewFamilies)
            {
                var path = a.NewFamilyCategory.GetValueOrDefault(name);
                var family = new ProductFamily
                {
                    Id = Uuid.New(), CategoryId = path is null ? null : categoryIds[path], Name = name, IsActive = true, CreatedAt = now, CreatedByUserId = ActorId,
                };
                db.ProductFamilies.Add(family);
                familyIds[name] = family.Id;
            }
            await db.SaveChangesAsync(ct);

            var skus = new List<string>();
            foreach (var d in a.Drafts.Where(d => d.Status == ImportRowStatus.Ready))
            {
                var command = d.Command! with
                {
                    CategoryId = d.CategoryPath is null ? null : categoryIds[d.CategoryPath],
                    FamilyId = d.FamilyName is null ? null : familyIds[d.FamilyName],
                };
                await products.CreateAsync(command, writeAudit: false, ct);
                skus.Add(d.Sku);
            }
            return (new ImportResult(skus.Count, a.Preview.Existing, a.Preview.NewCategories.Count, a.Preview.NewFamilies.Count),
                skus, a.Preview.NewCategories, a.Preview.NewFamilies);
        }, ct);

        await audit.WriteAsync(new AuditEntry(AuditActions.ProductsImported, TenantId, ActorId, "Product", null,
            new { file = fileName, created = result.Created, skipped = result.Skipped, skus = created, categories, families }), ct);
        return result;
    }

    // ------------------------------------------------------------------ reading the file

    private sealed class Draft
    {
        public int Row;
        public string Sku = "", Name = "";
        public string? TypeText, CategoryText, FamilyText, BaseUnitText;
        public decimal? Retail;
        public string UnitsText = "";
        public string? CategoryPath;   // canonical path, existing or new
        public string? FamilyName;     // canonical name, existing or new
        public SaveProductCommand? Command;
        public ImportRowStatus Status = ImportRowStatus.Ready;
        public readonly List<string> Errors = [];
    }

    private sealed record Analysis(
        ImportPreview Preview, IReadOnlyList<Draft> Drafts, IReadOnlyDictionary<string, Guid> CategoryIds, IReadOnlyDictionary<string, Guid> FamilyIds,
        IReadOnlyDictionary<string, string?> NewFamilyCategory);

    private sealed record Sheet(IXLWorksheet Ws, Dictionary<string, int> Columns, List<int> Rows)
    {
        public string? Text(int row, string key)
        {
            if (!Columns.TryGetValue(key, out var col)) return null;
            var s = Ws.Cell(row, col).GetFormattedString().Trim();
            return s.Length == 0 ? null : s;
        }
    }

    private async Task<Analysis> AnalyseAsync(Stream file, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        ms.Position = 0;
        XLWorkbook wb;
        try { wb = new XLWorkbook(ms); }
        catch (Exception) { throw ProblemException.BadRequest(ProductErrors.ImportFileInvalid, "This file could not be read. Upload an Excel workbook (.xlsx)."); }

        using (wb)
        {
            var fileErrors = new List<string>();
            var ps = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name.Trim(), ProductsSheet, StringComparison.OrdinalIgnoreCase)) ?? wb.Worksheets.First();
            var us = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name.Trim(), UnitsSheet, StringComparison.OrdinalIgnoreCase));
            var products = Read(ps, ProductColumns, fileErrors, $"The {ps.Name} sheet");
            var units = us is null ? null : Read(us, UnitColumns, fileErrors, $"The {us.Name} sheet");
            if (products is not null && products.Rows.Count > MaxRows)
                fileErrors.Add($"The file has {products.Rows.Count} products; import at most {MaxRows} at a time.");
            if (products is null || fileErrors.Count > 0)
                return new Analysis(new ImportPreview(0, 0, 0, 0, [], [], fileErrors, []), [], new Dictionary<string, Guid>(), new Dictionary<string, Guid>(),
                    new Dictionary<string, string?>());
            return await CheckAsync(products, units, fileErrors, ct);
        }
    }

    /// <summary>Finds the columns by their headers on row 1 and the rows with something in them.</summary>
    private static Sheet? Read(IXLWorksheet ws, (string Key, string Header, string[] Aliases, bool Required)[] columns, List<string> fileErrors, string what)
    {
        var map = new Dictionary<string, int>();
        var lastCol = ws.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
        for (var c = 1; c <= lastCol; c++)
        {
            var h = Key(ws.Cell(1, c).GetFormattedString());
            var col = columns.FirstOrDefault(x => Key(x.Header) == h || x.Aliases.Contains(h));
            if (col.Key is not null && !map.ContainsKey(col.Key)) map[col.Key] = c;
        }
        var missing = columns.Where(c => c.Required && !map.ContainsKey(c.Key)).Select(c => c.Header.TrimEnd('*', ' ')).ToList();
        if (missing.Count > 0)
        {
            fileErrors.Add($"{what} has no {string.Join(", ", missing)} column. Start from the template.");
            return null;
        }
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        var rows = new List<int>();
        for (var r = 2; r <= lastRow; r++)
            if (map.Values.Any(c => !ws.Cell(r, c).IsEmpty() && ws.Cell(r, c).GetFormattedString().Trim().Length > 0)) rows.Add(r);
        return new Sheet(ws, map, rows);

        static string Key(string header) => string.Join(' ', header.Replace("*", "").Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private async Task<Analysis> CheckAsync(Sheet ps, Sheet? us, List<string> fileErrors, CancellationToken ct)
    {
        await unitService.EnsureDefaultsAsync(ct);
        var master = await db.MeasureUnits.AsNoTracking().ToListAsync(ct);
        var categories = await CategoryPathsAsync(ct);
        var categoryIds = categories.ToDictionary(c => c.Path, c => c.Id, StringComparer.OrdinalIgnoreCase);
        var canonicalPath = categories.ToDictionary(c => c.Path, c => c.Path, StringComparer.OrdinalIgnoreCase);
        var families = await db.ProductFamilies.AsNoTracking().Select(f => new { f.Id, f.Name }).ToListAsync(ct);
        var familyIds = families.ToDictionary(f => f.Name, f => f.Id, StringComparer.OrdinalIgnoreCase);
        var branchRows = await db.Branches.AsNoTracking().Select(b => new { b.Id, b.Code, b.Name }).ToListAsync(ct);
        var existing = (await db.Products.AsNoTracking().Select(p => p.Sku).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        MeasureUnit? Unit(string? text) => text is null ? null :
            master.FirstOrDefault(u => string.Equals(u.Code, text, StringComparison.OrdinalIgnoreCase))
            ?? master.FirstOrDefault(u => string.Equals(u.Name, text, StringComparison.OrdinalIgnoreCase));

        var drafts = new List<Draft>();
        var newCategories = new List<string>();
        var newFamilies = new List<string>();
        var newFamilyCategory = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var skuRow = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nameRow = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // The Units sheet, by SKU.
        var unitRows = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        if (us is not null)
            foreach (var r in us.Rows)
            {
                var sku = us.Text(r, "sku");
                if (sku is null) { fileErrors.Add($"Units row {r}: enter the product's SKU."); continue; }
                if (!unitRows.TryGetValue(sku, out var list)) unitRows[sku] = list = [];
                list.Add(r);
            }

        foreach (var r in ps.Rows)
        {
            var d = new Draft
            {
                Row = r, Sku = ps.Text(r, "sku") ?? "", Name = ps.Text(r, "name") ?? "", TypeText = ps.Text(r, "type"),
                CategoryText = ps.Text(r, "category"), FamilyText = ps.Text(r, "family"), BaseUnitText = ps.Text(r, "baseunit"),
            };
            drafts.Add(d);
            var e = d.Errors;
            if (d.Sku.Length == 0) e.Add("Enter the SKU.");
            if (d.Name.Length == 0) e.Add("Enter the name.");
            if (d.Sku.Length > 0)
            {
                if (skuRow.TryGetValue(d.Sku, out var first)) e.Add($"The SKU is also on row {first}.");
                else skuRow[d.Sku] = r;
            }
            if (d.Sku.Length > 0 && existing.Contains(d.Sku))
            {
                d.Status = ImportRowStatus.Exists;
                d.UnitsText = d.BaseUnitText ?? "";
                unitRows.Remove(d.Sku);   // its units stay as they are
                if (e.Count == 0) continue;
            }
            if (d.Name.Length > 0)
            {
                if (nameRow.TryGetValue(d.Name, out var first)) e.Add($"The name is also on row {first}.");
                else nameRow[d.Name] = r;
            }

            var type = ParseType(d.TypeText);
            if (type is null) e.Add(d.TypeText is null ? "Choose the type." : $"\"{d.TypeText}\" is not a product type (Raw, Consumable, SemiFinished, Finished, Scrap, Trading).");
            var baseUnit = Unit(d.BaseUnitText);
            if (baseUnit is null) e.Add(d.BaseUnitText is null ? "Enter the base unit." : $"The unit \"{d.BaseUnitText}\" is not in Units of measure.");

            decimal? Number(Sheet s, int row, string key, string label, List<string> errors)
            {
                if (!s.Columns.TryGetValue(key, out var col)) return null;
                var cell = s.Ws.Cell(row, col);
                if (cell.Value.IsNumber) return (decimal)cell.Value.GetNumber();
                var t = cell.GetFormattedString().Trim().Replace(",", "");
                if (t.Length == 0) return null;
                if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) return v;
                errors.Add($"{label} \"{t}\" is not a number.");
                return null;
            }
            bool? Flag(Sheet s, int row, string key, string label, List<string> errors)
            {
                var t = s.Text(row, key)?.ToLowerInvariant();
                if (t is null) return null;
                if (t is "yes" or "y" or "true" or "1") return true;
                if (t is "no" or "n" or "false" or "0") return false;
                errors.Add($"{label}: enter Yes or No.");
                return null;
            }

            var weight = Number(ps, r, "weight", "Weight per piece", e);
            var cost = Number(ps, r, "cost", "Cost rate", e);
            d.Retail = Number(ps, r, "retail", "Retail price", e);
            var wholesale = Number(ps, r, "wholesale", "Wholesale price", e);
            var dealer = Number(ps, r, "dealer", "Dealer price", e);
            var reorder = Number(ps, r, "reorder", "Reorder level", e);
            var batch = Flag(ps, r, "batch", "Batch tracked", e) ?? false;
            var active = Flag(ps, r, "active", "Active", e) ?? true;

            // Category: walk the existing tree; the rest of the path is new.
            if (d.CategoryText is not null)
            {
                var parts = d.CategoryText.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                string? path = null;
                foreach (var part in parts)
                {
                    if (part.Length > 100) { e.Add("A category name is at most 100 characters."); path = null; break; }
                    var candidate = path is null ? part : path + CatalogService.PathSeparator + part;
                    if (canonicalPath.TryGetValue(candidate, out var known)) path = known;
                    else
                    {
                        canonicalPath[candidate] = candidate;
                        newCategories.Add(candidate);
                        path = candidate;
                    }
                }
                d.CategoryPath = path;
            }

            // Family: by name; a new one goes under the category of its first row.
            if (d.FamilyText is not null)
            {
                if (d.FamilyText.Length > 150) e.Add("A family name is at most 150 characters.");
                else if (familyIds.Keys.FirstOrDefault(k => string.Equals(k, d.FamilyText, StringComparison.OrdinalIgnoreCase)) is { } known) d.FamilyName = known;
                else if (newFamilies.FirstOrDefault(k => string.Equals(k, d.FamilyText, StringComparison.OrdinalIgnoreCase)) is { } planned) d.FamilyName = planned;
                else
                {
                    newFamilies.Add(d.FamilyText);
                    newFamilyCategory[d.FamilyText] = d.CategoryPath;
                    d.FamilyName = d.FamilyText;
                }
            }

            var branchIds = new List<Guid>();
            foreach (var b in (ps.Text(r, "branches") ?? "").Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var code = b.Split('—', 2)[0].Trim();   // "HO — Head office" from the Lists sheet
                var hit = branchRows.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase))
                          ?? branchRows.FirstOrDefault(x => string.Equals(x.Name, b, StringComparison.OrdinalIgnoreCase));
                if (hit is null) e.Add($"The branch \"{b}\" is not one of this company's branches.");
                else if (!branchIds.Contains(hit.Id)) branchIds.Add(hit.Id);
            }

            var attributes = new List<ProductAttributeItem>();
            foreach (var a in (ps.Text(r, "attributes") ?? "").Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var cut = a.IndexOfAny(['=', ':']);
                if (cut <= 0) { e.Add($"Attribute \"{a}\": write it as name = value."); continue; }
                attributes.Add(new ProductAttributeItem(a[..cut].Trim(), a[(cut + 1)..].Trim()));
            }

            // Units: the base unit with the row's prices, then the Units sheet's rows in order.
            var unitList = new List<SaveProductUnit>();
            var unitNames = new List<string>();
            if (baseUnit is not null)
            {
                unitList.Add(new SaveProductUnit(ProductUnitKind.Standard, baseUnit.Id, null, null, null, false, true, false, false, d.Retail, wholesale, dealer));
                unitNames.Add(baseUnit.Code);
            }
            if (d.Sku.Length > 0 && unitRows.Remove(d.Sku, out var rows))
                foreach (var ur in rows)
                {
                    var ue = new List<string>();
                    var name = us!.Text(ur, "unit");
                    var qty = Number(us, ur, "qty", "Qty", ue);
                    var ofText = us.Text(ur, "of");
                    var retail = Number(us, ur, "retail", "Retail price", ue);
                    var whole = Number(us, ur, "wholesale", "Wholesale price", ue);
                    var deal = Number(us, ur, "dealer", "Dealer price", ue);
                    var purchase = Flag(us, ur, "purchase", "Default purchase", ue) ?? false;
                    var sale = Flag(us, ur, "sale", "Default sale", ue) ?? false;
                    if (name is null) ue.Add("enter the unit or packing.");
                    else if (Unit(name) is { } mu)
                    {
                        if (mu.Id == baseUnit?.Id)
                        {
                            if (retail is not null || whole is not null || deal is not null || qty is not null)
                                ue.Add($"{mu.Code} is the base unit; its prices go on the Products sheet.");
                            if (purchase || sale)   // only the defaults to set
                                unitList[0] = unitList[0] with { IsPurchaseDefault = purchase, IsSaleDefault = sale };
                        }
                        else
                        {
                            string? defRef = null;
                            if (qty is not null || ofText is not null)
                            {
                                if (qty is null || Unit(ofText) is not { } by) ue.Add($"{mu.Code}: to change its size give the Qty and a unit in Of, or leave both empty.");
                                else defRef = $"U:{by.Id}";
                            }
                            unitList.Add(new SaveProductUnit(ProductUnitKind.Standard, mu.Id, null, defRef is null ? null : qty, defRef, false, true, purchase, sale, retail, whole, deal));
                            unitNames.Add(defRef is null ? mu.Code : $"{mu.Code} ({ProductService.Qty(qty!.Value)} {Unit(ofText)!.Code})");
                        }
                    }
                    else
                    {
                        if (qty is null || ofText is null) ue.Add($"Packing {name}: give how many (Qty) of which unit or packing (Of).");
                        else
                        {
                            var defRef = Unit(ofText) is { } by ? $"U:{by.Id}" : $"P:{ofText}";
                            unitList.Add(new SaveProductUnit(ProductUnitKind.Pack, null, name, qty, defRef, false, true, purchase, sale, retail, whole, deal));
                            unitNames.Add($"{name} ({ProductService.Qty(qty.Value)} {Unit(ofText)?.Code ?? ofText})");
                        }
                    }
                    e.AddRange(ue.Select(x => $"Units row {ur}: {x}"));
                }
            d.UnitsText = string.Join(", ", unitNames);

            if (d.Status == ImportRowStatus.Exists) continue;   // only its duplicate-SKU error remains to show
            if (e.Count == 0)
            {
                d.Command = new SaveProductCommand(d.Sku, d.Name, ps.Text(r, "nameur"), type!.Value, null, null, baseUnit!.Id, weight, batch, reorder, cost,
                    ps.Text(r, "notes"), active, attributes, branchIds, unitList);
                try
                {
                    // New categories and families do not exist yet: check without them; existing ones are checked as the form does.
                    await products.ValidateNewAsync(d.Command with
                    {
                        CategoryId = d.CategoryPath is not null && categoryIds.TryGetValue(d.CategoryPath, out var cid) ? cid : null,
                        FamilyId = d.FamilyName is not null && familyIds.TryGetValue(d.FamilyName, out var fid) ? fid : null,
                    }, ct);
                }
                catch (ProblemException ex) { e.Add(ex.Title); }
            }
        }

        foreach (var (sku, rows) in unitRows)
            fileErrors.Add($"Units row {string.Join(", ", rows)}: the SKU {sku} is not on the Products sheet.");

        foreach (var d in drafts.Where(d => d.Errors.Count > 0)) d.Status = ImportRowStatus.Error;
        // A new category or family only counts when a row that will be created uses it.
        var used = drafts.Where(d => d.Status != ImportRowStatus.Exists).ToList();
        var usedPaths = used.Where(d => d.CategoryPath is not null).Select(d => d.CategoryPath!).ToList();
        usedPaths.AddRange(newFamilies.Where(f => used.Any(d => d.FamilyName == f)).Select(f => newFamilyCategory[f]).OfType<string>());
        var keepCategories = newCategories.Where(p => usedPaths.Any(u => string.Equals(u, p, StringComparison.OrdinalIgnoreCase)
            || u.StartsWith(p + CatalogService.PathSeparator, StringComparison.OrdinalIgnoreCase))).ToList();
        var keepFamilies = newFamilies.Where(f => used.Any(d => d.FamilyName == f)).ToList();

        var items = drafts.Select(d => new ImportRowItem(d.Row, d.Sku, d.Name, d.TypeText, d.CategoryPath ?? d.CategoryText, d.FamilyName ?? d.FamilyText,
            d.BaseUnitText, d.UnitsText, d.Retail, d.Status, d.Errors)).ToList();
        var preview = new ImportPreview(items.Count, items.Count(i => i.Status == ImportRowStatus.Ready), items.Count(i => i.Status == ImportRowStatus.Exists),
            items.Count(i => i.Status == ImportRowStatus.Error), keepCategories, keepFamilies, fileErrors, items);
        return new Analysis(preview, drafts, categoryIds, familyIds, newFamilyCategory);
    }

    private static ProductType? ParseType(string? text)
    {
        var t = text?.Replace(" ", "").Replace("-", "").Replace("_", "").ToLowerInvariant();
        return t switch
        {
            null or "" => null,
            "raw" or "rawmaterial" or "rawmaterials" => ProductType.Raw,
            "consumable" or "consumables" => ProductType.Consumable,
            "semifinished" or "semifinishedgood" or "semifinishedgoods" or "semi" => ProductType.SemiFinished,
            "finished" or "finishedgood" or "finishedgoods" => ProductType.Finished,
            "scrap" => ProductType.Scrap,
            "trading" or "tradinggood" or "tradinggoods" => ProductType.Trading,
            "service" or "services" => ProductType.Service,
            _ => null,
        };
    }

    private async Task<List<(Guid Id, string Path)>> CategoryPathsAsync(CancellationToken ct)
    {
        var rows = await db.ProductCategories.AsNoTracking().Select(c => new { c.Id, c.ParentId, c.Name }).ToListAsync(ct);
        var byId = rows.ToDictionary(c => c.Id);
        string PathOf(Guid id)
        {
            var parts = new List<string>();
            for (Guid? at = id; at is { } cur && byId.TryGetValue(cur, out var c) && parts.Count < 50; at = c.ParentId) parts.Insert(0, c.Name);
            return string.Join(CatalogService.PathSeparator, parts);
        }
        return rows.Select(c => (c.Id, PathOf(c.Id))).OrderBy(c => c.Item2).ToList();
    }
}
