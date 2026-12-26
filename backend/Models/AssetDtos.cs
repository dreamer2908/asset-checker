using System.Text.Json.Serialization;

namespace AssetChecker.Models
{
    /// <summary>
    /// Data Transfer Object representing an individual asset item for API responses and Excel export.
    /// Property names correspond to the exact Chinese field names expected by the frontend.
    /// </summary>
    public class AssetDto
    {
        /// <summary>Gets or sets the asset ID (資產編號).</summary>
        [JsonPropertyName("資產編號")]
        public string 資產編號 { get; set; } = string.Empty;

        /// <summary>Gets or sets the asset name (資產名稱).</summary>
        [JsonPropertyName("資產名稱")]
        public string 資產名稱 { get; set; } = string.Empty;

        /// <summary>Gets or sets the asset specification (資產規格).</summary>
        [JsonPropertyName("資產規格")]
        public string 資產規格 { get; set; } = string.Empty;

        /// <summary>Gets or sets the custodian employee code (保管人).</summary>
        [JsonPropertyName("保管人")]
        public string 保管人 { get; set; } = string.Empty;

        /// <summary>Gets or sets the custodian employee name (姓名).</summary>
        [JsonPropertyName("姓名")]
        public string 姓名 { get; set; } = string.Empty;

        /// <summary>Gets or sets the custodian department code (保管代號).</summary>
        [JsonPropertyName("保管代號")]
        public string 保管代號 { get; set; } = string.Empty;

        /// <summary>Gets or sets the custodian department name (保管人部門).</summary>
        [JsonPropertyName("保管人部門")]
        public string 保管人部門 { get; set; } = string.Empty;

        /// <summary>Gets or sets the storage location code or text (放置地點).</summary>
        [JsonPropertyName("放置地點")]
        public string 放置地點 { get; set; } = string.Empty;

        /// <summary>Gets or sets the storage location display name (放置地點名稱, populated in T100 mode).</summary>
        [JsonPropertyName("放置地點名稱")]
        public string 放置地點名稱 { get; set; } = string.Empty;

        /// <summary>Gets or sets the supplier vendor code (供應廠商).</summary>
        [JsonPropertyName("供應廠商")]
        public string 供應廠商 { get; set; } = string.Empty;

        /// <summary>Gets or sets the supplier vendor abbreviation (供應商簡稱).</summary>
        [JsonPropertyName("供應商簡稱")]
        public string 供應商簡稱 { get; set; } = string.Empty;

        /// <summary>Gets or sets the management category code (管理區分).</summary>
        [JsonPropertyName("管理區分")]
        public string 管理區分 { get; set; } = string.Empty;

        /// <summary>Gets or sets the remarks/notes (備註).</summary>
        [JsonPropertyName("備註")]
        public string 備註 { get; set; } = string.Empty;
    }

    /// <summary>
    /// API response wrapper containing paged asset data array and total matching record count.
    /// </summary>
    public class AssetsResponse
    {
        /// <summary>Gets or sets the list of asset DTOs matching the query for the requested page.</summary>
        [JsonPropertyName("data")]
        public List<AssetDto> Data { get; set; } = new();

        /// <summary>Gets or sets the total count of matching asset records before pagination.</summary>
        [JsonPropertyName("total")]
        public int Total { get; set; }
    }

    /// <summary>
    /// Data Transfer Object representing a custodian search record.
    /// </summary>
    public class CustodianDto
    {
        [JsonPropertyName("保管人")]
        public string 保管人 { get; set; } = string.Empty;

        [JsonPropertyName("姓名")]
        public string 姓名 { get; set; } = string.Empty;

        [JsonPropertyName("保管代號")]
        public string 保管代號 { get; set; } = string.Empty;

        [JsonPropertyName("保管人部門")]
        public string 保管人部門 { get; set; } = string.Empty;

        [JsonPropertyName("isBookmarked")]
        public bool IsBookmarked { get; set; }
    }

    /// <summary>
    /// Data Transfer Object representing a department search record.
    /// </summary>
    public class DepartmentDto
    {
        [JsonPropertyName("保管代號")]
        public string 保管代號 { get; set; } = string.Empty;

        [JsonPropertyName("保管人部門")]
        public string 保管人部門 { get; set; } = string.Empty;

        [JsonPropertyName("isBookmarked")]
        public bool IsBookmarked { get; set; }
    }

    /// <summary>
    /// Data Transfer Object representing a storage location search record.
    /// </summary>
    public class LocationDto
    {
        [JsonPropertyName("放置地點")]
        public string 放置地點 { get; set; } = string.Empty;

        [JsonPropertyName("放置地點名稱")]
        public string 放置地點名稱 { get; set; } = string.Empty;

        [JsonPropertyName("isBookmarked")]
        public bool IsBookmarked { get; set; }
    }

    /// <summary>
    /// Data Transfer Object representing a management category dropdown option.
    /// </summary>
    public class ManagerTypeDto
    {
        [JsonPropertyName("code")]
        public string Code { get; set; } = string.Empty;

        [JsonPropertyName("label")]
        public string Label { get; set; } = string.Empty;
    }

    /// <summary>
    /// Data Transfer Object exposing active data source capabilities to the frontend.
    /// </summary>
    public class AppConfigDto
    {
        [JsonPropertyName("dataSource")]
        public string DataSource { get; set; } = string.Empty;

        [JsonPropertyName("supportsLocationLookup")]
        public bool SupportsLocationLookup { get; set; }

        [JsonPropertyName("companyName")]
        public string CompanyName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Request model for toggling a bookmark.
    /// </summary>
    public class ToggleBookmarkRequest
    {
        [JsonPropertyName("custodianCode")]
        public string CustodianCode { get; set; } = string.Empty;
    }

    /// <summary>
    /// Request model for editing asset custody info.
    /// </summary>
    public class EditAssetRequest
    {
        [JsonPropertyName("保管人")]
        public string 保管人 { get; set; } = string.Empty;

        [JsonPropertyName("保管代號")]
        public string 保管代號 { get; set; } = string.Empty;

        [JsonPropertyName("放置地點")]
        public string 放置地點 { get; set; } = string.Empty;

        [JsonPropertyName("備註")]
        public string 備註 { get; set; } = string.Empty;
    }

    /// <summary>
    /// Outcome returned by repository asset update operations.
    /// </summary>
    public class UpdateAssetResult
    {
        public bool Success { get; set; }
        public int StatusCode { get; set; }
        public string Message { get; set; } = string.Empty;

        public static UpdateAssetResult Ok(string message = "更新成功") =>
            new() { Success = true, StatusCode = 200, Message = message };

        public static UpdateAssetResult BadRequest(string message) =>
            new() { Success = false, StatusCode = 400, Message = message };

        public static UpdateAssetResult NotFound(string message) =>
            new() { Success = false, StatusCode = 404, Message = message };
    }
}
