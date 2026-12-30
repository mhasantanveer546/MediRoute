using System.Text.RegularExpressions;
using MediRoute.Services;
using MediRoute.Services.Data;
using MediRoute.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediRoute.Web.Controllers;

[Authorize(Roles = Roles.Admin)]
public class AdminController(
    IDashboardService dashboard, IInventoryService inventory, IAuditService audit,
    IRoadService roads, IBenchmarkService benchmarks, IDemoDataService demo) : Controller
{
    public async Task<IActionResult> Index() => View(await dashboard.GetAsync());   // DASH-01

    // ---- INV-01: medicine catalog ----
    public async Task<IActionResult> Medicines(int? edit)
    {
        var form = new MedicineForm();
        if (edit is int id && await inventory.GetMedicineAsync(id) is { } m)
            form = new MedicineForm { Id = m.Id, Name = m.Name, Category = m.Category, Price = m.Price };
        return View(await BuildMedicinesAsync(form));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveMedicine([Bind(Prefix = "Form")] MedicineForm form)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await inventory.SaveMedicineAsync(new Medicine { Id = form.Id, Name = form.Name, Category = form.Category ?? "", Price = form.Price ?? 0 });
                await audit.LogAsync(User.Identity?.Name, form.Id == 0 ? "Medicine added" : "Medicine updated", form.Name);
                TempData["Success"] = "Medicine saved.";
                return RedirectToAction(nameof(Medicines));
            }
            catch (InvalidOperationException ex) { ModelState.AddModelError("", ex.Message); }
        }
        return View(nameof(Medicines), await BuildMedicinesAsync(form));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMedicine(int id)
    {
        try
        {
            await inventory.DeleteMedicineAsync(id);
            await audit.LogAsync(User.Identity?.Name, "Medicine deleted", $"Medicine {id}");
            TempData["Success"] = "Medicine deleted.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Medicines));
    }

    private async Task<MedicinesViewModel> BuildMedicinesAsync(MedicineForm form)
        => new() { Rows = await inventory.GetCatalogAsync(null, "name"), Form = form };

    // ---- INV-04: stock batches ----
    public async Task<IActionResult> Batches() => View(await BuildBatchesAsync(new BatchForm()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddBatch([Bind(Prefix = "Form")] BatchForm form)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await inventory.AddBatchAsync(form.MedicineId, form.BatchNo, form.Expiry!.Value, form.Quantity!.Value);
                await audit.LogAsync(User.Identity?.Name, "Batch added", form.BatchNo);
                TempData["Success"] = "Batch added.";
                return RedirectToAction(nameof(Batches));
            }
            catch (InvalidOperationException ex) { ModelState.AddModelError("", ex.Message); }
        }
        return View(nameof(Batches), await BuildBatchesAsync(form));
    }

    private async Task<BatchesViewModel> BuildBatchesAsync(BatchForm form)
        => new() { Batches = await inventory.GetBatchesAsync(), Medicines = await inventory.GetCatalogAsync(null, "name"), Form = form };

    // ---- INV-05: batch recall ----
    public async Task<IActionResult> Recall(string? batchNo)
    {
        var model = new RecallViewModel { BatchNo = batchNo?.Trim() };
        if (string.IsNullOrWhiteSpace(model.BatchNo)) return View(model);

        if (model.BatchNo.Length is < 3 or > 32 || !Regex.IsMatch(model.BatchNo, Rules.BatchPattern))
        {
            model.Error = "Enter a valid batch number (3 to 32 characters: letters, digits, hyphen, underscore or slash).";
            return View(model);
        }
        model.Rows = await inventory.RecallAsync(model.BatchNo);
        await audit.LogAsync(User.Identity?.Name, "Recall lookup", model.BatchNo);
        return View(model);
    }

    // ---- MAP-05: road blocking (the clicking happens on the map; the change is posted to /api/map/edges/{id}/state) ----
    public async Task<IActionResult> Roads() => View(await roads.GetNonOpenAsync());

    // ---- DASH-02: benchmark and impact page ----
    public IActionResult Benchmarks() => View(new BenchmarksViewModel { Report = benchmarks.Last, Running = benchmarks.IsRunning });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunBenchmarks(int seed = 42)
    {
        try
        {
            var report = await benchmarks.RunAsync(Math.Clamp(seed, 0, 1_000_000));
            await audit.LogAsync(User.Identity?.Name, "Benchmark run", $"seed {report.Seed}");
            TempData["Success"] = $"Benchmark finished in {report.TotalSeconds:0.0} s.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Benchmarks));
    }

    // ---- DATA-04: searchable audit history ----
    public async Task<IActionResult> Audit(string? q)
    {
        q = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        ViewData["Search"] = q;
        return View(await audit.GetRecentAsync(q, 200));
    }

    // ---- DATA-03: one-click reset ----
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetDemo(string? confirm)
    {
        if (!string.Equals(confirm?.Trim(), "RESET", StringComparison.Ordinal))
        {
            TempData["Error"] = "Type RESET (capital letters) to confirm the reset.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            await demo.ResetAsync(User.Identity?.Name);
            TempData["Success"] = "Demo data was reset to its starting state.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }
}
