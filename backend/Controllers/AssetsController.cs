using AssetChecker.Models;
using AssetChecker.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AssetChecker.Controllers
{
    [ApiController]
    public class AssetsController : ControllerBase
    {
        private readonly IAssetRepository _repository;
        private readonly IniSettingsService _settingsService;
        private readonly WorkflowOptions _workflowOptions;

        public AssetsController(
            IAssetRepository repository,
            IniSettingsService settingsService,
            IOptions<WorkflowOptions> workflowOptions)
        {
            _repository = repository;
            _settingsService = settingsService;
            _workflowOptions = workflowOptions.Value;
        }

        [HttpGet("api/config")]
        public IActionResult GetConfig()
        {
            return Ok(new AppConfigDto
            {
                DataSource = _repository.DataSourceName,
                SupportsLocationLookup = _repository.SupportsLocationLookup,
                CompanyName = _workflowOptions.CompanyName ?? WorkflowOptions.DefaultCompanyName
            });
        }

        [HttpGet("api/manager-types")]
        public async Task<IActionResult> GetManagerTypes()
        {
            var managerTypes = await _repository.GetManagerTypesAsync();
            return Ok(managerTypes);
        }

        [HttpGet("assets")]
        [HttpGet("api/assets")]
        public async Task<IActionResult> GetAssets(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? managerType = null,
            [FromQuery] string? assetId = null)
        {
            var result = await _repository.GetAssetsAsync(page, pageSize, managerType, assetId);
            return Ok(result);
        }

        [HttpGet("export")]
        [HttpGet("api/export")]
        public async Task<IActionResult> Export(
            [FromQuery] string? managerType = null,
            [FromQuery] string? assetId = null)
        {
            var data = await _repository.GetAssetsForExportAsync(managerType, assetId);
            bool includeLocationName = _repository.SupportsLocationLookup;

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("資產");

            string[] headers = includeLocationName
                ? new[]
                {
                    "資產編號", "資產名稱", "資產規格", "保管人", "姓名", "保管代號",
                    "保管人部門", "放置地點", "放置地點名稱", "供應廠商", "供應商簡稱", "管理區分", "備註"
                }
                : new[]
                {
                    "資產編號", "資產名稱", "資產規格", "保管人", "姓名", "保管代號",
                    "保管人部門", "放置地點", "供應廠商", "供應商簡稱", "管理區分", "備註"
                };

            for (int col = 0; col < headers.Length; col++)
            {
                worksheet.Cell(1, col + 1).Value = headers[col];
            }

            for (int row = 0; row < data.Count; row++)
            {
                var item = data[row];
                int col = 1;
                worksheet.Cell(row + 2, col++).Value = item.資產編號;
                worksheet.Cell(row + 2, col++).Value = item.資產名稱;
                worksheet.Cell(row + 2, col++).Value = item.資產規格;
                worksheet.Cell(row + 2, col++).Value = item.保管人;
                worksheet.Cell(row + 2, col++).Value = item.姓名;
                worksheet.Cell(row + 2, col++).Value = item.保管代號;
                worksheet.Cell(row + 2, col++).Value = item.保管人部門;
                worksheet.Cell(row + 2, col++).Value = item.放置地點;
                if (includeLocationName)
                {
                    worksheet.Cell(row + 2, col++).Value = item.放置地點名稱;
                }
                worksheet.Cell(row + 2, col++).Value = item.供應廠商;
                worksheet.Cell(row + 2, col++).Value = item.供應商簡稱;
                worksheet.Cell(row + 2, col++).Value = item.管理區分;
                worksheet.Cell(row + 2, col++).Value = item.備註;
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var content = stream.ToArray();

            return File(
                content,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "assets.xlsx");
        }

        [HttpGet("api/bookmarks")]
        public IActionResult GetBookmarks()
        {
            var bookmarks = _settingsService.GetBookmarkedCustodians();
            return Ok(bookmarks.ToList());
        }

        [HttpPost("api/bookmarks/toggle")]
        public IActionResult ToggleBookmark([FromBody] ToggleBookmarkRequest req)
        {
            if (string.IsNullOrWhiteSpace(req?.CustodianCode))
            {
                return BadRequest("Custodian code cannot be empty.");
            }
            bool isBookmarked = _settingsService.ToggleCustodianBookmark(req.CustodianCode);
            var allBookmarks = _settingsService.GetBookmarkedCustodians();
            return Ok(new
            {
                custodianCode = req.CustodianCode.Trim(),
                isBookmarked,
                bookmarks = allBookmarks.ToList()
            });
        }

        [HttpGet("api/bookmarks/departments")]
        public IActionResult GetDepartmentBookmarks()
        {
            var bookmarks = _settingsService.GetBookmarkedDepartments();
            return Ok(bookmarks.ToList());
        }

        [HttpPost("api/bookmarks/toggle-dept")]
        public IActionResult ToggleDepartmentBookmark([FromBody] ToggleBookmarkRequest req)
        {
            if (string.IsNullOrWhiteSpace(req?.CustodianCode))
            {
                return BadRequest("Department code cannot be empty.");
            }
            bool isBookmarked = _settingsService.ToggleDepartmentBookmark(req.CustodianCode);
            var allBookmarks = _settingsService.GetBookmarkedDepartments();
            return Ok(new
            {
                departmentCode = req.CustodianCode.Trim(),
                isBookmarked,
                bookmarks = allBookmarks.ToList()
            });
        }

        [HttpGet("api/bookmarks/locations")]
        public IActionResult GetLocationBookmarks()
        {
            var bookmarks = _settingsService.GetBookmarkedLocations();
            return Ok(bookmarks.ToList());
        }

        [HttpPost("api/bookmarks/toggle-location")]
        public IActionResult ToggleLocationBookmark([FromBody] ToggleBookmarkRequest req)
        {
            if (string.IsNullOrWhiteSpace(req?.CustodianCode))
            {
                return BadRequest("Location value cannot be empty.");
            }
            bool isBookmarked = _settingsService.ToggleLocationBookmark(req.CustodianCode);
            var allBookmarks = _settingsService.GetBookmarkedLocations();
            return Ok(new
            {
                location = req.CustodianCode.Trim(),
                isBookmarked,
                bookmarks = allBookmarks.ToList()
            });
        }

        [HttpGet("api/custodians")]
        public async Task<IActionResult> GetCustodians(
            [FromQuery] string? q = null,
            [FromQuery] string? deptCode = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            var result = await _repository.GetCustodiansAsync(q, deptCode, page, pageSize);
            return Ok(result);
        }

        [HttpGet("api/custodians/details/{code}")]
        public async Task<IActionResult> GetCustodianDetail(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return NotFound();

            var item = await _repository.GetCustodianDetailAsync(code);
            if (item == null)
            {
                return NotFound(new { message = "Custodian not found" });
            }

            return Ok(item);
        }

        [HttpGet("api/departments")]
        public async Task<IActionResult> GetDepartments(
            [FromQuery] string? q = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            var result = await _repository.GetDepartmentsAsync(q, page, pageSize);
            return Ok(result);
        }

        [HttpGet("api/locations")]
        public async Task<IActionResult> GetLocations(
            [FromQuery] string? q = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            var result = await _repository.GetLocationsAsync(q, page, pageSize);
            return Ok(result);
        }

        [HttpPut("assets/{id}")]
        [HttpPut("api/assets/{id}")]
        public async Task<IActionResult> UpdateAsset(string id, [FromBody] EditAssetRequest req)
        {
            if (string.IsNullOrWhiteSpace(id)) return BadRequest("Asset ID is required.");

            var result = await _repository.UpdateAssetAsync(id, req);
            if (!result.Success)
            {
                if (result.StatusCode == 404)
                {
                    return NotFound(new { message = result.Message });
                }
                return BadRequest(new { message = result.Message });
            }

            return Ok(new { success = true, message = result.Message });
        }
    }
}
