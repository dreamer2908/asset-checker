using AssetChecker.Models;

namespace AssetChecker.Services
{
    public interface IAssetRepository
    {
        string DataSourceName { get; }
        bool SupportsLocationLookup { get; }

        Task<AssetsResponse> GetAssetsAsync(int page, int pageSize, string? managerType, string? assetId);
        Task<List<AssetDto>> GetAssetsForExportAsync(string? managerType, string? assetId);
        Task<List<ManagerTypeDto>> GetManagerTypesAsync();
        Task<List<CustodianDto>> GetCustodiansAsync(string? q, string? deptCode, int page, int pageSize);
        Task<CustodianDto?> GetCustodianDetailAsync(string code);
        Task<List<DepartmentDto>> GetDepartmentsAsync(string? q, int page, int pageSize);
        Task<List<LocationDto>> GetLocationsAsync(string? q, int page, int pageSize);
        Task<UpdateAssetResult> UpdateAssetAsync(string assetId, EditAssetRequest req);
    }
}
