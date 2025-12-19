using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Inventory_Management.Models;
using Inventory_Management.Data;
using Inventory_Management.Helpers;

namespace Inventory_Management.Pages
{
    public class tablesModel : PageModel
    {
        private readonly ApplicationDbContext _context;

        public tablesModel(ApplicationDbContext context)
        {
            _context = context;
        }

        public IList<Asset> Assets { get; set; } = new List<Asset>();
        public IList<Assignment> Assignments { get; set; } = new List<Assignment>();
        public Dictionary<int, string> AssetAges { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, int> AssetAgeYears { get; set; } = new Dictionary<int, int>();
        public List<SelectListItem> AvailableAssets { get; set; } = new List<SelectListItem>();
        public List<SelectListItem> AvailableEmployees { get; set; } = new List<SelectListItem>();

        // ---------------- GET ----------------
        public async Task<IActionResult> OnGetAsync()
        {
            // Check authentication
            if (!SessionHelper.IsAuthenticated(HttpContext))
            {
                return RedirectToPage("/SignIn");
            }

            try
            {
                // Load Assets
                Assets = await _context.Assets
                    .Include(a => a.Assignments!)
                        .ThenInclude(a => a.Employee)
                    .OrderBy(a => a.AssetID)
                    .ToListAsync();

                // Calculate ages for all assets
                foreach (var asset in Assets)
                {
                    var (ageString, ageYears) = CalculateAssetAge(asset);
                    AssetAges[asset.AssetID] = ageString;
                    AssetAgeYears[asset.AssetID] = ageYears;
                }

                // Load Assignments
                Assignments = await _context.Assignments
                    .Include(a => a.Asset)
                    .Include(a => a.Employee)
                    .Include(a => a.Admin)
                    .OrderBy(a => a.AssetID)
                    .ToListAsync();

                // Load available assets for dropdown (all assets)
                AvailableAssets = await _context.Assets
                    .OrderBy(a => a.AssetName)
                    .Select(a => new SelectListItem
                    {
                        Value = a.AssetID.ToString(),
                        Text = $"{a.AssetTag} - {a.AssetName}"
                    })
                    .ToListAsync();

                // Load available employees for dropdown
                AvailableEmployees = await _context.Employees
                    .OrderBy(e => e.EmployeeName)
                    .Select(e => new SelectListItem
                    {
                        Value = e.EmployeeID.ToString(),
                        Text = e.EmployeeName ?? "Unknown"
                    })
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading tables: {ex.Message}");
                Assets = new List<Asset>();
                Assignments = new List<Assignment>();
                AssetAges = new Dictionary<int, string>();
                AssetAgeYears = new Dictionary<int, int>();
                AvailableAssets = new List<SelectListItem>();
                AvailableEmployees = new List<SelectListItem>();
            }

            return Page();
        }

        // -------------- POST: Save Asset (AJAX) --------------
        public async Task<IActionResult> OnPostSaveAssetAsync([FromBody] Asset asset)
        {
            if (asset == null)
                return new JsonResult(new { success = false, message = "Invalid data." });

            if (string.IsNullOrWhiteSpace(asset.AssetName))
                return new JsonResult(new { success = false, message = "Asset Name is required." });

            if (string.IsNullOrWhiteSpace(asset.AssetTag))
                return new JsonResult(new { success = false, message = "Asset Tag is required." });

            try
            {
                // Calculate age if purchase date is provided
                if (asset.PurchaseDate.HasValue)
                {
                    var age = CalculateAgeFromDate(asset.PurchaseDate.Value);
                    asset.Age = $"{age.years} yrs {age.months} months";
                }

                if (asset.AssetID == 0)
                {
                    // Adding new asset - check for duplicate asset tag
                    var duplicate = await _context.Assets
                        .FirstOrDefaultAsync(x => x.AssetTag == asset.AssetTag);

                    if (duplicate != null)
                    {
                        return new JsonResult(new
                        {
                            success = false,
                            message = $"Asset Tag '{asset.AssetTag}' already exists."
                        });
                    }

                    _context.Assets.Add(asset);
                }
                else
                {
                    // Updating existing asset - check for duplicate asset tag (excluding current asset)
                    var duplicate = await _context.Assets
                        .FirstOrDefaultAsync(x => x.AssetTag == asset.AssetTag &&
                                                  x.AssetID != asset.AssetID);

                    if (duplicate != null)
                    {
                        return new JsonResult(new
                        {
                            success = false,
                            message = $"Asset Tag '{asset.AssetTag}' already exists."
                        });
                    }

                    var existingAsset = await _context.Assets.FindAsync(asset.AssetID);
                    if (existingAsset == null)
                    {
                        return new JsonResult(new { success = false, message = "Asset not found." });
                    }

                    // Update all properties
                    existingAsset.AssetName = asset.AssetName;
                    existingAsset.AssetTag = asset.AssetTag;
                    existingAsset.Type = asset.Type;
                    existingAsset.Domain = asset.Domain;
                    existingAsset.OSType = asset.OSType;
                    existingAsset.OS = asset.OS;
                    existingAsset.Model = asset.Model;
                    existingAsset.Manufacturer = asset.Manufacturer;
                    existingAsset.FortiEDR = asset.FortiEDR;
                    existingAsset.IPAddress = asset.IPAddress;
                    existingAsset.MACAddress = asset.MACAddress;
                    existingAsset.SerialNumber = asset.SerialNumber;
                    existingAsset.Area = asset.Area;
                    existingAsset.Location = asset.Location;
                    existingAsset.PurchaseDate = asset.PurchaseDate;
                    existingAsset.WarrantyDate = asset.WarrantyDate;
                    existingAsset.Age = asset.Age;
                    existingAsset.Remarks = asset.Remarks;

                    _context.Assets.Update(existingAsset);
                }

                await _context.SaveChangesAsync();

                return new JsonResult(new
                {
                    success = true,
                    message = asset.AssetID == 0 ? "Asset added successfully." : "Asset updated successfully.",
                    id = asset.AssetID
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Save asset error: {ex.Message}");
                return new JsonResult(new { success = false, message = "Error saving asset. Please try again." });
            }
        }

        // -------------- POST: Save Assignment (AJAX) --------------
        public async Task<IActionResult> OnPostSaveAssignmentAsync([FromBody] SaveAssignmentRequest request)
        {
            if (request == null)
                return new JsonResult(new { success = false, message = "Invalid assignment." });

            if (request.AssetID <= 0)
                return new JsonResult(new { success = false, message = "Please select an asset." });

            if (string.IsNullOrWhiteSpace(request.EmployeeName))
                return new JsonResult(new { success = false, message = "Please enter employee name." });

            try
            {
                // Check if asset exists
                var assetExists = await _context.Assets.AnyAsync(a => a.AssetID == request.AssetID);
                if (!assetExists)
                {
                    return new JsonResult(new { success = false, message = "Selected asset does not exist." });
                }

                // Find or create employee
                Employee employee;
                if (request.EmployeeID > 0)
                {
                    // Editing existing assignment
                    employee = await _context.Employees.FindAsync(request.EmployeeID);
                    if (employee == null)
                    {
                        return new JsonResult(new { success = false, message = "Employee not found." });
                    }
                    employee.EmployeeName = request.EmployeeName;
                }
                else
                {
                    // Creating new assignment - check if employee exists by name
                    employee = await _context.Employees.FirstOrDefaultAsync(e => e.EmployeeName == request.EmployeeName);

                    if (employee == null)
                    {
                        // Create new employee
                        employee = new Employee
                        {
                            EmployeeName = request.EmployeeName
                        };
                        _context.Employees.Add(employee);
                        await _context.SaveChangesAsync();
                    }
                }

                var existing = await _context.Assignments
                    .FirstOrDefaultAsync(a => a.AssetID == request.AssetID &&
                                              a.EmployeeID == employee.EmployeeID);

                if (existing != null)
                {
                    // Update existing assignment
                    existing.Status = string.IsNullOrWhiteSpace(request.Status) ? "Active" : request.Status;
                    existing.AdminID = request.AdminID;

                    _context.Assignments.Update(existing);
                    await _context.SaveChangesAsync();
                    return new JsonResult(new { success = true, message = "Assignment updated successfully." });
                }
                else
                {
                    // Check if asset is already assigned to someone else with Active status
                    var activeAssignment = await _context.Assignments
                        .Include(a => a.Employee)
                        .FirstOrDefaultAsync(a => a.AssetID == request.AssetID &&
                                                  a.Status == "Active");

                    if (activeAssignment != null)
                    {
                        return new JsonResult(new
                        {
                            success = false,
                            message = $"Asset is already actively assigned to {activeAssignment.Employee?.EmployeeName ?? "another employee"}."
                        });
                    }

                    // Create new assignment
                    var newAssignment = new Assignment
                    {
                        AssetID = request.AssetID,
                        EmployeeID = employee.EmployeeID,
                        Status = string.IsNullOrWhiteSpace(request.Status) ? "Active" : request.Status,
                        AdminID = request.AdminID
                    };

                    _context.Assignments.Add(newAssignment);
                    await _context.SaveChangesAsync();
                    return new JsonResult(new { success = true, message = "Assignment created successfully." });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Save assignment error: {ex.Message}");
                return new JsonResult(new { success = false, message = "Error saving assignment. Please try again." });
            }
        }

        // Add this class inside the same namespace
        public class SaveAssignmentRequest
        {
            public int AssetID { get; set; }
            public int EmployeeID { get; set; }
            public string EmployeeName { get; set; }
            public string Status { get; set; }
            public int? AdminID { get; set; }
        }

        // ---------- GET: Asset Details (AJAX) ----------
        public async Task<IActionResult> OnGetAssetDetailsAsync(int id)
        {
            try
            {
                var asset = await _context.Assets.FindAsync(id);

                if (asset == null)
                    return new JsonResult(new { success = false, message = "Asset not found." });

                return new JsonResult(new
                {
                    success = true,
                    data = new
                    {
                        asset.AssetID,
                        asset.AssetName,
                        asset.AssetTag,
                        asset.Type,
                        asset.Domain,
                        asset.OSType,
                        asset.OS,
                        asset.Model,
                        asset.Manufacturer,
                        asset.FortiEDR,
                        asset.IPAddress,
                        asset.MACAddress,
                        asset.SerialNumber,
                        asset.Area,
                        asset.Location,
                        purchaseDate = asset.PurchaseDate?.ToString("yyyy-MM-dd"),
                        warrantyDate = asset.WarrantyDate?.ToString("yyyy-MM-dd"),
                        age = asset.Age,
                        asset.Remarks
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Get asset details error: {ex.Message}");
                return new JsonResult(new { success = false, message = "Error retrieving asset details." });
            }
        }

        // ---------- GET: Assignment Details (AJAX) ----------
        public async Task<IActionResult> OnGetAssignmentDetailsAsync(int assetId, int employeeId)
        {
            try
            {
                var assignment = await _context.Assignments
                    .Include(a => a.Asset)
                    .Include(a => a.Employee)
                    .Include(a => a.Admin)
                    .FirstOrDefaultAsync(a => a.AssetID == assetId && a.EmployeeID == employeeId);

                if (assignment == null)
                    return new JsonResult(new { success = false, message = "Assignment not found." });

                return new JsonResult(new
                {
                    success = true,
                    data = new
                    {
                        assignment.AssetID,
                        assignment.EmployeeID,
                        assignment.AdminID,
                        assignment.Status,
                        assetName = assignment.Asset?.AssetName,
                        assetTag = assignment.Asset?.AssetTag,
                        employeeName = assignment.Employee?.EmployeeName
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Get assignment details error: {ex.Message}");
                return new JsonResult(new { success = false, message = "Error retrieving assignment details." });
            }
        }

        // ---------- POST: Delete Asset (AJAX) ----------
        public async Task<IActionResult> OnPostDeleteAssetAsync(int id)
        {
            try
            {
                var asset = await _context.Assets
                    .Include(a => a.Assignments)
                    .FirstOrDefaultAsync(a => a.AssetID == id);

                if (asset == null)
                    return new JsonResult(new { success = false, message = "Asset not found." });

                // Check if asset has active assignments
                var activeAssignments = asset.Assignments?.Any(a => a.Status == "Active") ?? false;
                if (activeAssignments)
                {
                    return new JsonResult(new
                    {
                        success = false,
                        message = "Cannot delete asset with active assignments. Please remove or update assignments first."
                    });
                }

                _context.Assets.Remove(asset);
                await _context.SaveChangesAsync();

                return new JsonResult(new
                {
                    success = true,
                    message = $"Asset '{asset.AssetTag}' deleted successfully."
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Delete asset error: {ex.Message}");
                return new JsonResult(new { success = false, message = "Error deleting asset. Please try again." });
            }
        }

        // ---------- POST: Delete Assignment (AJAX) ----------
        public async Task<IActionResult> OnPostDeleteAssignmentAsync(int assetId, int employeeId)
        {
            try
            {
                var assignment = await _context.Assignments
                    .Include(a => a.Asset)
                    .Include(a => a.Employee)
                    .FirstOrDefaultAsync(a => a.AssetID == assetId && a.EmployeeID == employeeId);

                if (assignment == null)
                    return new JsonResult(new { success = false, message = "Assignment not found." });

                var assetTag = assignment.Asset?.AssetTag ?? "Unknown";
                var employeeName = assignment.Employee?.EmployeeName ?? "Unknown";

                _context.Assignments.Remove(assignment);
                await _context.SaveChangesAsync();

                return new JsonResult(new
                {
                    success = true,
                    message = $"Assignment of {assetTag} to {employeeName} deleted successfully."
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Delete assignment error: {ex.Message}");
                return new JsonResult(new { success = false, message = "Error deleting assignment. Please try again." });
            }
        }

        // ---------- GET: Export Assets CSV ----------
        public async Task<IActionResult> OnGetExportAssetsCsvAsync()
        {
            try
            {
                var assets = await _context.Assets
                    .OrderBy(a => a.AssetID)
                    .ToListAsync();

                var csv = new StringBuilder();
                csv.AppendLine("AssetID,AssetTag,AssetName,Type,Domain,OSType,OS,Model,Manufacturer,IPAddress,Area,MACAddress,PurchaseDate,WarrantyDate,Age,SerialNumber,Location,Remarks");

                foreach (var asset in assets)
                {
                    csv.AppendLine($"{asset.AssetID}," +
                        $"\"{EscapeCsv(asset.AssetTag)}\"," +
                        $"\"{EscapeCsv(asset.AssetName)}\"," +
                        $"\"{EscapeCsv(asset.Type)}\"," +
                        $"\"{EscapeCsv(asset.Domain)}\"," +
                        $"\"{EscapeCsv(asset.OSType)}\"," +
                        $"\"{EscapeCsv(asset.OS)}\"," +
                        $"\"{EscapeCsv(asset.Model)}\"," +
                        $"\"{EscapeCsv(asset.Manufacturer)}\"," +
                        $"\"{EscapeCsv(asset.IPAddress)}\"," +
                        $"\"{EscapeCsv(asset.Area)}\"," +
                        $"\"{EscapeCsv(asset.MACAddress)}\"," +
                        $"{asset.PurchaseDate?.ToString("yyyy-MM-dd") ?? ""}," +
                        $"{asset.WarrantyDate?.ToString("yyyy-MM-dd") ?? ""}," +
                        $"\"{EscapeCsv(asset.Age)}\"," +
                        $"\"{EscapeCsv(asset.SerialNumber)}\"," +
                        $"\"{EscapeCsv(asset.Location)}\"," +
                        $"\"{EscapeCsv(asset.FortiEDR)}\"," +
                        $"\"{EscapeCsv(asset.Remarks)}\"");
                }

                var bytes = Encoding.UTF8.GetBytes(csv.ToString());
                var fileName = $"Assets_Export_{DateTime.Now:yyyyMMdd_HHmmss}.csv";

                return File(bytes, "text/csv", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Export assets CSV error: {ex.Message}");
                TempData["ErrorMessage"] = "Error exporting assets to CSV.";
                return RedirectToPage();
            }
        }

        // ---------- GET: Export Assignments CSV ----------
        public async Task<IActionResult> OnGetExportAssignmentsCsvAsync()
        {
            try
            {
                var assignments = await _context.Assignments
                    .Include(a => a.Asset)
                    .Include(a => a.Employee)
                    .Include(a => a.Admin)
                    .OrderBy(a => a.AssetID)
                    .ToListAsync();

                var csv = new StringBuilder();
                csv.AppendLine("AssetID,AssetTag,AssetName,EmployeeID,EmployeeName,Status,AdminName");

                foreach (var assignment in assignments)
                {
                    csv.AppendLine($"{assignment.AssetID}," +
                        $"\"{EscapeCsv(assignment.Asset?.AssetTag)}\"," +
                        $"\"{EscapeCsv(assignment.Asset?.AssetName)}\"," +
                        $"{assignment.EmployeeID}," +
                        $"\"{EscapeCsv(assignment.Employee?.EmployeeName)}\"," +
                        $"\"{EscapeCsv(assignment.Status)}\"," +
                        $"\"{EscapeCsv(assignment.Admin?.FullName)}\"");
                }

                var bytes = Encoding.UTF8.GetBytes(csv.ToString());
                var fileName = $"Assignments_Export_{DateTime.Now:yyyyMMdd_HHmmss}.csv";

                return File(bytes, "text/csv", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Export assignments CSV error: {ex.Message}");
                TempData["ErrorMessage"] = "Error exporting assignments to CSV.";
                return RedirectToPage();
            }
        }

        // ---------- Helper functions ----------
        private (string, int) CalculateAssetAge(Asset asset)
        {
            if (!asset.PurchaseDate.HasValue)
                return ("N/A", 0);

            var (years, months) = CalculateAgeFromDate(asset.PurchaseDate.Value);
            return ($"{years} yrs {months} months", years);
        }

        private (int years, int months) CalculateAgeFromDate(DateTime date)
        {
            var now = DateTime.Now;
            int years = now.Year - date.Year;
            int months = now.Month - date.Month;

            if (months < 0)
            {
                years--;
                months += 12;
            }

            return (years, months);
        }

        private string EscapeCsv(string? value)
        {
            if (string.IsNullOrEmpty(value))
                return "";

            // Escape quotes by doubling them
            return value.Replace("\"", "\"\"");
        }
    }
}