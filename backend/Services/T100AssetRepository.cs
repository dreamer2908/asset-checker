using System.Text;
using AssetChecker.Models;
using Dapper;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace AssetChecker.Services
{
    public class T100AssetRepository : IAssetRepository
    {
        private readonly string _connectionString;
        private readonly T100Options _options;
        private readonly IniSettingsService _settingsService;

        public string DataSourceName => "T100";
        public bool SupportsLocationLookup => true;

        public T100AssetRepository(
            IConfiguration configuration,
            IOptions<T100Options> options,
            IniSettingsService settingsService)
        {
            _connectionString = configuration.GetConnectionString("T100Connection") ?? string.Empty;
            _options = options.Value;
            _settingsService = settingsService;
        }

        private OracleConnection CreateConnection()
        {
            return new OracleConnection(_connectionString);
        }

        private static string ToLikePattern(string term)
        {
            string trimmed = term.Trim();
            bool hasWildcards = trimmed.Contains('?') || trimmed.Contains('_') || trimmed.Contains('*') || trimmed.Contains('%');
            return (hasWildcards
                ? trimmed.Replace('?', '_').Replace('*', '%')
                : $"%{trimmed}%").ToLowerInvariant();
        }

        private static string? BuildPrefixPattern(string? prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix)) return null;
            return $"{prefix.Trim().ToUpperInvariant()}%";
        }

        private static string AddBookmarkParameters(DynamicParameters parameters, IEnumerable<string> bookmarks, string prefix = "bm")
        {
            var names = new List<string>();
            int index = 0;
            foreach (var value in bookmarks)
            {
                string paramName = $"{prefix}{index}";
                parameters.Add(paramName, value.Trim());
                names.Add($":{paramName}");
                index++;
            }
            return string.Join(", ", names);
        }

        private void AddScopeParameters(DynamicParameters parameters)
        {
            parameters.Add("ent", _options.Enterprise);
            parameters.Add("company", _options.Company);
            parameters.Add("lang", _options.Language);
            parameters.Add("fallbackLang", _options.FallbackLanguage);
            parameters.Add("locCat", _options.LocationCategoryCode);
        }

        private static string BuildActiveAssetWhereClause(string? managerType, string? assetId, DynamicParameters parameters)
        {
            var sb = new StringBuilder();
            sb.Append(@"
WHERE h.faahent = :ent
  AND h.faah032 = :company
  AND h.faah016 > 0
  AND h.faah033 = 'Y'
  AND NVL(h.faah054, 'N') <> 'Y'
  AND h.faah029 IS NOT NULL");

            if (!string.IsNullOrWhiteSpace(managerType))
            {
                parameters.Add("managerType", managerType.Trim().ToUpperInvariant());
                sb.Append("\n  AND UPPER(TRIM(h.faah029)) = :managerType");
            }

            if (!string.IsNullOrWhiteSpace(assetId))
            {
                parameters.Add("assetPattern", ToLikePattern(assetId));
                sb.Append("\n  AND LOWER(TRIM(h.faah003)) LIKE :assetPattern");
            }

            return sb.ToString();
        }

        private const string AssetSelectColumns = @"
SELECT h.faah003 AS AssetId,
       h.faah012 AS AssetName,
       h.faah013 AS AssetSpec,
       h.faah025 AS CustodianCode,
       e.ooag011 AS CustodianName,
       h.faah026 AS DeptCode,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS DeptName,
       h.faah027 AS LocationCode,
       COALESCE(l_pref.oocql004, l_fb.oocql004) AS LocationName,
       h.faah041 AS VendorCode,
       COALESCE(p_pref.pmaal004, p_pref.pmaal003, p_fb.pmaal004, p_fb.pmaal003) AS VendorShortName,
       h.faah029 AS ManagerType,
       h.faah046 AS Remark
FROM faah_t h
LEFT JOIN ooag_t e
  ON e.ooagent = h.faahent
 AND e.ooag001 = h.faah025
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = h.faahent
 AND d_pref.ooefl001 = h.faah026
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = h.faahent
 AND d_fb.ooefl001 = h.faah026
 AND d_fb.ooefl002 = :fallbackLang
LEFT JOIN oocql_t l_pref
  ON l_pref.oocqlent = h.faahent
 AND l_pref.oocql001 = :locCat
 AND l_pref.oocql002 = h.faah027
 AND l_pref.oocql003 = :lang
LEFT JOIN oocql_t l_fb
  ON l_fb.oocqlent = h.faahent
 AND l_fb.oocql001 = :locCat
 AND l_fb.oocql002 = h.faah027
 AND l_fb.oocql003 = :fallbackLang
LEFT JOIN pmaal_t p_pref
  ON p_pref.pmaalent = h.faahent
 AND p_pref.pmaal001 = h.faah041
 AND p_pref.pmaal002 = :lang
LEFT JOIN pmaal_t p_fb
  ON p_fb.pmaalent = h.faahent
 AND p_fb.pmaal001 = h.faah041
 AND p_fb.pmaal002 = :fallbackLang";

        private static AssetDto MapAssetRow(AssetRow row) => new()
        {
            資產編號 = row.AssetId?.Trim() ?? "",
            資產名稱 = row.AssetName?.Trim() ?? "",
            資產規格 = row.AssetSpec?.Trim() ?? "",
            保管人 = row.CustodianCode?.Trim() ?? "",
            姓名 = row.CustodianName?.Trim() ?? "",
            保管代號 = row.DeptCode?.Trim() ?? "",
            保管人部門 = row.DeptName?.Trim() ?? "",
            放置地點 = row.LocationCode?.Trim() ?? "",
            放置地點名稱 = row.LocationName?.Trim() ?? "",
            供應廠商 = row.VendorCode?.Trim() ?? "",
            供應商簡稱 = row.VendorShortName?.Trim() ?? "",
            管理區分 = row.ManagerType?.Trim() ?? "",
            備註 = row.Remark?.Trim() ?? ""
        };

        public async Task<AssetsResponse> GetAssetsAsync(int page, int pageSize, string? managerType, string? assetId)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;
            int offset = (page - 1) * pageSize;

            using var conn = CreateConnection();
            await conn.OpenAsync();

            var countParams = new DynamicParameters();
            countParams.Add("ent", _options.Enterprise);
            countParams.Add("company", _options.Company);
            string whereClause = BuildActiveAssetWhereClause(managerType, assetId, countParams);

            string countSql = $"SELECT COUNT(*) FROM faah_t h {whereClause}";
            int total = await conn.ExecuteScalarAsync<int>(countSql, countParams);

            var dataParams = new DynamicParameters();
            AddScopeParameters(dataParams);
            string dataWhereClause = BuildActiveAssetWhereClause(managerType, assetId, dataParams);
            dataParams.Add("offset", offset);
            dataParams.Add("pageSize", pageSize);

            string dataSql = $@"{AssetSelectColumns}
{dataWhereClause}
ORDER BY h.faah003
OFFSET :offset ROWS FETCH NEXT :pageSize ROWS ONLY";

            var rows = await conn.QueryAsync<AssetRow>(dataSql, dataParams);
            return new AssetsResponse
            {
                Data = rows.Select(MapAssetRow).ToList(),
                Total = total
            };
        }

        public async Task<List<AssetDto>> GetAssetsForExportAsync(string? managerType, string? assetId)
        {
            using var conn = CreateConnection();
            await conn.OpenAsync();

            var dataParams = new DynamicParameters();
            AddScopeParameters(dataParams);
            string whereClause = BuildActiveAssetWhereClause(managerType, assetId, dataParams);

            string sql = $@"{AssetSelectColumns}
{whereClause}
ORDER BY h.faah003";

            var rows = await conn.QueryAsync<AssetRow>(sql, dataParams);
            return rows.Select(MapAssetRow).ToList();
        }

        public async Task<List<ManagerTypeDto>> GetManagerTypesAsync()
        {
            using var conn = CreateConnection();
            await conn.OpenAsync();

            var parameters = new DynamicParameters();
            parameters.Add("ent", _options.Enterprise);
            parameters.Add("company", _options.Company);
            string whereClause = BuildActiveAssetWhereClause(null, null, parameters);

            string sql = $@"
SELECT TRIM(h.faah029) AS Code,
       MAX(TRIM(e.ooag011)) AS Name
FROM faah_t h
LEFT JOIN ooag_t e
  ON e.ooagent = h.faahent
 AND e.ooag001 = h.faah029
{whereClause}
GROUP BY TRIM(h.faah029)
ORDER BY TRIM(h.faah029)";

            var rows = await conn.QueryAsync<CodeNameRow>(sql, parameters);
            return rows
                .Where(r => !string.IsNullOrWhiteSpace(r.Code))
                .Select(r =>
                {
                    string code = r.Code!.Trim();
                    string name = r.Name?.Trim() ?? "";
                    return new ManagerTypeDto
                    {
                        Code = code,
                        Label = string.IsNullOrEmpty(name) ? code : $"{code} - {name}"
                    };
                })
                .ToList();
        }

        public async Task<List<CustodianDto>> GetCustodiansAsync(string? q, string? deptCode, int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;

            var bookmarks = _settingsService.GetBookmarkedCustodians();
            q = q?.Trim();
            deptCode = deptCode?.Trim();

            using var conn = CreateConnection();
            await conn.OpenAsync();

            var responseList = new List<CustodianDto>();

            // Always fetch ALL bookmarked custodians on page 1 and pin them to top regardless of search query
            if (page == 1 && bookmarks.Count > 0)
            {
                var bmParams = new DynamicParameters();
                bmParams.Add("ent", _options.Enterprise);
                bmParams.Add("lang", _options.Language);
                bmParams.Add("fallbackLang", _options.FallbackLanguage);
                string bmIn = AddBookmarkParameters(bmParams, bookmarks);

                string bmSql = $@"
SELECT TRIM(e.ooag001) AS CustodianCode,
       TRIM(e.ooag011) AS CustodianName,
       TRIM(e.ooag003) AS DeptCode,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS DeptName
FROM ooag_t e
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = e.ooagent
 AND d_pref.ooefl001 = e.ooag003
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = e.ooagent
 AND d_fb.ooefl001 = e.ooag003
 AND d_fb.ooefl002 = :fallbackLang
WHERE e.ooagent = :ent
  AND e.ooagstus = 'Y'
  AND TRIM(e.ooag001) IN ({bmIn})
ORDER BY e.ooag001";

                var bmRows = await conn.QueryAsync<CustodianRow>(bmSql, bmParams);
                responseList.AddRange(bmRows.Select(r => new CustodianDto
                {
                    保管人 = r.CustodianCode?.Trim() ?? "",
                    姓名 = r.CustodianName?.Trim() ?? "",
                    保管代號 = r.DeptCode?.Trim() ?? "",
                    保管人部門 = r.DeptName?.Trim() ?? "",
                    IsBookmarked = true
                }));
            }

            var parameters = new DynamicParameters();
            parameters.Add("ent", _options.Enterprise);
            parameters.Add("lang", _options.Language);
            parameters.Add("fallbackLang", _options.FallbackLanguage);

            var whereSb = new StringBuilder();
            whereSb.Append("WHERE e.ooagent = :ent AND e.ooagstus = 'Y'");

            if (!string.IsNullOrEmpty(q))
            {
                parameters.Add("pattern", ToLikePattern(q));
                whereSb.Append(" AND (LOWER(TRIM(e.ooag001)) LIKE :pattern OR LOWER(TRIM(e.ooag011)) LIKE :pattern)");
            }
            else if (!string.IsNullOrEmpty(deptCode))
            {
                parameters.Add("deptCode", deptCode);
                whereSb.Append(" AND TRIM(e.ooag003) = :deptCode");
            }

            int offset = (page - 1) * pageSize;
            parameters.Add("offset", offset);
            parameters.Add("pageSize", pageSize);

            string searchSql = $@"
SELECT TRIM(e.ooag001) AS CustodianCode,
       TRIM(e.ooag011) AS CustodianName,
       TRIM(e.ooag003) AS DeptCode,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS DeptName
FROM ooag_t e
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = e.ooagent
 AND d_pref.ooefl001 = e.ooag003
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = e.ooagent
 AND d_fb.ooefl001 = e.ooag003
 AND d_fb.ooefl002 = :fallbackLang
{whereSb}
ORDER BY e.ooag001
OFFSET :offset ROWS FETCH NEXT :pageSize ROWS ONLY";

            var searchRows = await conn.QueryAsync<CustodianRow>(searchSql, parameters);
            var searchDtos = searchRows.Select(r =>
            {
                string code = r.CustodianCode?.Trim() ?? "";
                return new CustodianDto
                {
                    保管人 = code,
                    姓名 = r.CustodianName?.Trim() ?? "",
                    保管代號 = r.DeptCode?.Trim() ?? "",
                    保管人部門 = r.DeptName?.Trim() ?? "",
                    IsBookmarked = bookmarks.Contains(code)
                };
            }).ToList();

            // Fallback rule if search results on page 1 are <= 1
            if (page == 1 && searchDtos.Count <= 1 && !string.IsNullOrEmpty(q))
            {
                string cleanTerm = q.Replace("*", "").Replace("%", "").Replace("?", "").Replace("_", "").Trim();
                var fbParams = new DynamicParameters();
                fbParams.Add("ent", _options.Enterprise);
                fbParams.Add("lang", _options.Language);
                fbParams.Add("fallbackLang", _options.FallbackLanguage);
                fbParams.Add("cleanTerm", cleanTerm);

                string fbSql = @"
SELECT TRIM(e.ooag001) AS CustodianCode,
       TRIM(e.ooag011) AS CustodianName,
       TRIM(e.ooag003) AS DeptCode,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS DeptName
FROM ooag_t e
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = e.ooagent
 AND d_pref.ooefl001 = e.ooag003
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = e.ooagent
 AND d_fb.ooefl001 = e.ooag003
 AND d_fb.ooefl002 = :fallbackLang
WHERE e.ooagent = :ent
  AND e.ooagstus = 'Y'
  AND TRIM(e.ooag001) >= :cleanTerm
ORDER BY e.ooag001
FETCH FIRST 10 ROWS ONLY";

                var fbRows = await conn.QueryAsync<CustodianRow>(fbSql, fbParams);
                foreach (var r in fbRows)
                {
                    string code = r.CustodianCode?.Trim() ?? "";
                    if (!searchDtos.Any(s => s.保管人.Equals(code, StringComparison.OrdinalIgnoreCase)))
                    {
                        searchDtos.Add(new CustodianDto
                        {
                            保管人 = code,
                            姓名 = r.CustodianName?.Trim() ?? "",
                            保管代號 = r.DeptCode?.Trim() ?? "",
                            保管人部門 = r.DeptName?.Trim() ?? "",
                            IsBookmarked = bookmarks.Contains(code)
                        });
                    }
                }
            }

            foreach (var item in searchDtos)
            {
                if (!responseList.Any(r => r.保管人.Equals(item.保管人, StringComparison.OrdinalIgnoreCase)))
                {
                    responseList.Add(item);
                }
            }

            return responseList;
        }

        public async Task<CustodianDto?> GetCustodianDetailAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;

            using var conn = CreateConnection();
            await conn.OpenAsync();

            var parameters = new DynamicParameters();
            parameters.Add("ent", _options.Enterprise);
            parameters.Add("lang", _options.Language);
            parameters.Add("fallbackLang", _options.FallbackLanguage);
            parameters.Add("code", code.Trim());

            const string sql = @"
SELECT TRIM(e.ooag001) AS CustodianCode,
       TRIM(e.ooag011) AS CustodianName,
       TRIM(e.ooag003) AS DeptCode,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS DeptName
FROM ooag_t e
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = e.ooagent
 AND d_pref.ooefl001 = e.ooag003
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = e.ooagent
 AND d_fb.ooefl001 = e.ooag003
 AND d_fb.ooefl002 = :fallbackLang
WHERE e.ooagent = :ent
  AND TRIM(e.ooag001) = :code
FETCH FIRST 1 ROWS ONLY";

            var row = await conn.QueryFirstOrDefaultAsync<CustodianRow>(sql, parameters);
            if (row == null) return null;

            return new CustodianDto
            {
                保管人 = row.CustodianCode?.Trim() ?? "",
                姓名 = row.CustodianName?.Trim() ?? "",
                保管代號 = row.DeptCode?.Trim() ?? "",
                保管人部門 = row.DeptName?.Trim() ?? ""
            };
        }

        public async Task<List<DepartmentDto>> GetDepartmentsAsync(string? q, int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;

            var bookmarks = _settingsService.GetBookmarkedDepartments();
            string? deptPrefix = BuildPrefixPattern(_options.DepartmentCodePrefix);
            q = q?.Trim();

            using var conn = CreateConnection();
            await conn.OpenAsync();

            var responseList = new List<DepartmentDto>();

            if (page == 1 && bookmarks.Count > 0)
            {
                var bmParams = new DynamicParameters();
                bmParams.Add("ent", _options.Enterprise);
                bmParams.Add("lang", _options.Language);
                bmParams.Add("fallbackLang", _options.FallbackLanguage);
                string bmIn = AddBookmarkParameters(bmParams, bookmarks);

                string bmPrefixClause = "";
                if (deptPrefix != null)
                {
                    bmParams.Add("deptPrefix", deptPrefix);
                    bmPrefixClause = "\n  AND UPPER(TRIM(d.ooef001)) LIKE :deptPrefix";
                }

                string bmSql = $@"
SELECT TRIM(d.ooef001) AS Code,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS Name
FROM ooef_t d
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = d.ooefent
 AND d_pref.ooefl001 = d.ooef001
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = d.ooefent
 AND d_fb.ooefl001 = d.ooef001
 AND d_fb.ooefl002 = :fallbackLang
WHERE d.ooefent = :ent
  AND d.ooefstus = 'Y'
  AND TRIM(d.ooef001) IN ({bmIn}){bmPrefixClause}
ORDER BY d.ooef001";

                var bmRows = await conn.QueryAsync<CodeNameRow>(bmSql, bmParams);
                responseList.AddRange(bmRows.Select(r => new DepartmentDto
                {
                    保管代號 = r.Code?.Trim() ?? "",
                    保管人部門 = r.Name?.Trim() ?? "",
                    IsBookmarked = true
                }));
            }

            var parameters = new DynamicParameters();
            parameters.Add("ent", _options.Enterprise);
            parameters.Add("lang", _options.Language);
            parameters.Add("fallbackLang", _options.FallbackLanguage);

            var whereSb = new StringBuilder();
            whereSb.Append("WHERE d.ooefent = :ent AND d.ooefstus = 'Y'");

            if (deptPrefix != null)
            {
                parameters.Add("deptPrefix", deptPrefix);
                whereSb.Append(" AND UPPER(TRIM(d.ooef001)) LIKE :deptPrefix");
            }

            if (!string.IsNullOrEmpty(q))
            {
                parameters.Add("pattern", ToLikePattern(q));
                whereSb.Append(" AND (LOWER(TRIM(d.ooef001)) LIKE :pattern OR LOWER(COALESCE(d_pref.ooefl003, d_fb.ooefl003, '')) LIKE :pattern)");
            }

            int offset = (page - 1) * pageSize;
            parameters.Add("offset", offset);
            parameters.Add("pageSize", pageSize);

            string searchSql = $@"
SELECT TRIM(d.ooef001) AS Code,
       COALESCE(d_pref.ooefl003, d_fb.ooefl003) AS Name
FROM ooef_t d
LEFT JOIN ooefl_t d_pref
  ON d_pref.ooeflent = d.ooefent
 AND d_pref.ooefl001 = d.ooef001
 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb
  ON d_fb.ooeflent = d.ooefent
 AND d_fb.ooefl001 = d.ooef001
 AND d_fb.ooefl002 = :fallbackLang
{whereSb}
ORDER BY d.ooef001
OFFSET :offset ROWS FETCH NEXT :pageSize ROWS ONLY";

            var searchRows = await conn.QueryAsync<CodeNameRow>(searchSql, parameters);
            var searchDtos = searchRows.Select(r =>
            {
                string code = r.Code?.Trim() ?? "";
                return new DepartmentDto
                {
                    保管代號 = code,
                    保管人部門 = r.Name?.Trim() ?? "",
                    IsBookmarked = bookmarks.Contains(code)
                };
            }).ToList();

            foreach (var item in searchDtos)
            {
                if (!responseList.Any(r => r.保管代號.Equals(item.保管代號, StringComparison.OrdinalIgnoreCase)))
                {
                    responseList.Add(item);
                }
            }

            return responseList;
        }

        public async Task<List<LocationDto>> GetLocationsAsync(string? q, int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;

            var bookmarks = _settingsService.GetBookmarkedLocations();
            string? locPrefix = BuildPrefixPattern(_options.LocationCodePrefix);
            q = q?.Trim();

            using var conn = CreateConnection();
            await conn.OpenAsync();

            var responseList = new List<LocationDto>();

            if (page == 1 && bookmarks.Count > 0)
            {
                var bmParams = new DynamicParameters();
                bmParams.Add("ent", _options.Enterprise);
                bmParams.Add("locCat", _options.LocationCategoryCode);
                bmParams.Add("lang", _options.Language);
                bmParams.Add("fallbackLang", _options.FallbackLanguage);
                string bmIn = AddBookmarkParameters(bmParams, bookmarks);

                string bmPrefixClause = "";
                if (locPrefix != null)
                {
                    bmParams.Add("locPrefix", locPrefix);
                    bmPrefixClause = "\n  AND UPPER(TRIM(c.oocql002)) LIKE :locPrefix";
                }

                string bmSql = $@"
SELECT TRIM(c.oocql002) AS Code,
       COALESCE(MAX(l_pref.oocql004), MAX(l_fb.oocql004), '') AS Name
FROM oocql_t c
LEFT JOIN oocql_t l_pref
  ON l_pref.oocqlent = c.oocqlent
 AND l_pref.oocql001 = c.oocql001
 AND l_pref.oocql002 = c.oocql002
 AND l_pref.oocql003 = :lang
LEFT JOIN oocql_t l_fb
  ON l_fb.oocqlent = c.oocqlent
 AND l_fb.oocql001 = c.oocql001
 AND l_fb.oocql002 = c.oocql002
 AND l_fb.oocql003 = :fallbackLang
WHERE c.oocqlent = :ent
  AND c.oocql001 = :locCat
  AND TRIM(c.oocql002) IN ({bmIn}){bmPrefixClause}
GROUP BY TRIM(c.oocql002)
ORDER BY TRIM(c.oocql002)";

                var bmRows = await conn.QueryAsync<CodeNameRow>(bmSql, bmParams);
                responseList.AddRange(bmRows.Select(r => new LocationDto
                {
                    放置地點 = r.Code?.Trim() ?? "",
                    放置地點名稱 = r.Name?.Trim() ?? "",
                    IsBookmarked = true
                }));
            }

            var parameters = new DynamicParameters();
            parameters.Add("ent", _options.Enterprise);
            parameters.Add("locCat", _options.LocationCategoryCode);
            parameters.Add("lang", _options.Language);
            parameters.Add("fallbackLang", _options.FallbackLanguage);

            string innerPrefixClause = "";
            if (locPrefix != null)
            {
                parameters.Add("locPrefix", locPrefix);
                innerPrefixClause = "\n      AND UPPER(TRIM(c.oocql002)) LIKE :locPrefix";
            }

            string outerFilter = "";
            if (!string.IsNullOrEmpty(q))
            {
                parameters.Add("pattern", ToLikePattern(q));
                outerFilter = "WHERE LOWER(l.Code) LIKE :pattern OR LOWER(l.Name) LIKE :pattern";
            }

            int offset = (page - 1) * pageSize;
            parameters.Add("offset", offset);
            parameters.Add("pageSize", pageSize);

            string searchSql = $@"
SELECT l.Code, l.Name
FROM (
    SELECT TRIM(c.oocql002) AS Code,
           COALESCE(MAX(l_pref.oocql004), MAX(l_fb.oocql004), '') AS Name
    FROM oocql_t c
    LEFT JOIN oocql_t l_pref
      ON l_pref.oocqlent = c.oocqlent
     AND l_pref.oocql001 = c.oocql001
     AND l_pref.oocql002 = c.oocql002
     AND l_pref.oocql003 = :lang
    LEFT JOIN oocql_t l_fb
      ON l_fb.oocqlent = c.oocqlent
     AND l_fb.oocql001 = c.oocql001
     AND l_fb.oocql002 = c.oocql002
     AND l_fb.oocql003 = :fallbackLang
    WHERE c.oocqlent = :ent
      AND c.oocql001 = :locCat{innerPrefixClause}
    GROUP BY TRIM(c.oocql002)
) l
{outerFilter}
ORDER BY l.Code
OFFSET :offset ROWS FETCH NEXT :pageSize ROWS ONLY";

            var searchRows = await conn.QueryAsync<CodeNameRow>(searchSql, parameters);
            var searchDtos = searchRows.Select(r =>
            {
                string code = r.Code?.Trim() ?? "";
                return new LocationDto
                {
                    放置地點 = code,
                    放置地點名稱 = r.Name?.Trim() ?? "",
                    IsBookmarked = bookmarks.Contains(code)
                };
            }).ToList();

            foreach (var item in searchDtos)
            {
                if (!responseList.Any(r => r.放置地點.Equals(item.放置地點, StringComparison.OrdinalIgnoreCase)))
                {
                    responseList.Add(item);
                }
            }

            return responseList;
        }

        public async Task<UpdateAssetResult> UpdateAssetAsync(string assetId, EditAssetRequest req)
        {
            if (string.IsNullOrWhiteSpace(assetId))
            {
                return UpdateAssetResult.BadRequest("Asset ID is required.");
            }

            string cleanAssetId = assetId.Trim();
            string custodianCode = req.保管人?.Trim() ?? "";
            string deptCode = req.保管代號?.Trim() ?? "";
            string location = req.放置地點?.Trim() ?? "";
            string remark = req.備註?.Trim() ?? "";

            if (custodianCode.Length > 20)
            {
                return UpdateAssetResult.BadRequest("保管人代碼長度不可超過 20 字元");
            }
            if (deptCode.Length > 10)
            {
                return UpdateAssetResult.BadRequest("保管代號長度不可超過 10 字元");
            }
            if (location.Length > 10)
            {
                return UpdateAssetResult.BadRequest("放置地點代碼長度不可超過 10 字元");
            }
            if (remark.Length > 255)
            {
                return UpdateAssetResult.BadRequest("備註長度不可超過 255 字元");
            }

            using var conn = CreateConnection();
            await conn.OpenAsync();

            // Validation 1: 保管人 must exist in OOAG_T
            int custodianCount = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM ooag_t WHERE ooagent = :ent AND TRIM(ooag001) = :custodianCode",
                new { ent = _options.Enterprise, custodianCode });
            if (custodianCount == 0)
            {
                return UpdateAssetResult.BadRequest($"保管人 ({custodianCode}) 在資料庫中不存在");
            }

            // Validation 2: 保管代號 must exist in OOEF_T (and match configured DepartmentCodePrefix if set)
            string? deptPrefix = BuildPrefixPattern(_options.DepartmentCodePrefix);
            var deptParams = new DynamicParameters();
            deptParams.Add("ent", _options.Enterprise);
            deptParams.Add("deptCode", deptCode);
            string deptSql = "SELECT COUNT(*) FROM ooef_t WHERE ooefent = :ent AND TRIM(ooef001) = :deptCode";
            if (deptPrefix != null)
            {
                deptParams.Add("deptPrefix", deptPrefix);
                deptSql += " AND UPPER(TRIM(ooef001)) LIKE :deptPrefix";
            }
            int deptCount = await conn.ExecuteScalarAsync<int>(deptSql, deptParams);
            if (deptCount == 0)
            {
                return UpdateAssetResult.BadRequest($"保管代號 ({deptCode}) 在資料庫中不存在");
            }

            // Validation 3: 放置地點 (if non-empty) must exist in OOCQL_T (category 3900, and match LocationCodePrefix if set)
            if (!string.IsNullOrEmpty(location))
            {
                string? locPrefix = BuildPrefixPattern(_options.LocationCodePrefix);
                var locParams = new DynamicParameters();
                locParams.Add("ent", _options.Enterprise);
                locParams.Add("locCat", _options.LocationCategoryCode);
                locParams.Add("location", location);
                string locSql = "SELECT COUNT(*) FROM oocql_t WHERE oocqlent = :ent AND oocql001 = :locCat AND TRIM(oocql002) = :location";
                if (locPrefix != null)
                {
                    locParams.Add("locPrefix", locPrefix);
                    locSql += " AND UPPER(TRIM(oocql002)) LIKE :locPrefix";
                }
                int locationCount = await conn.ExecuteScalarAsync<int>(locSql, locParams);
                if (locationCount == 0)
                {
                    return UpdateAssetResult.BadRequest($"放置地點 ({location}) 在資料庫中不存在");
                }
            }

            int rowsAffected = await conn.ExecuteAsync(@"
UPDATE faah_t
SET faah025 = :custodianCode,
    faah026 = :deptCode,
    faah027 = :location,
    faah046 = :remark,
    faahmoddt = LOCALTIMESTAMP(0)
WHERE faahent = :ent
  AND faah032 = :company
  AND TRIM(faah003) = :assetId",
                new
                {
                    custodianCode,
                    deptCode,
                    location,
                    remark,
                    ent = _options.Enterprise,
                    company = _options.Company,
                    assetId = cleanAssetId
                });

            if (rowsAffected == 0)
            {
                return UpdateAssetResult.NotFound($"找不到資產編號 ({cleanAssetId}) 的保管記錄");
            }

            return UpdateAssetResult.Ok();
        }

        private class AssetRow
        {
            public string? AssetId { get; set; }
            public string? AssetName { get; set; }
            public string? AssetSpec { get; set; }
            public string? CustodianCode { get; set; }
            public string? CustodianName { get; set; }
            public string? DeptCode { get; set; }
            public string? DeptName { get; set; }
            public string? LocationCode { get; set; }
            public string? LocationName { get; set; }
            public string? VendorCode { get; set; }
            public string? VendorShortName { get; set; }
            public string? ManagerType { get; set; }
            public string? Remark { get; set; }
        }

        private class CustodianRow
        {
            public string? CustodianCode { get; set; }
            public string? CustodianName { get; set; }
            public string? DeptCode { get; set; }
            public string? DeptName { get; set; }
        }

        private class CodeNameRow
        {
            public string? Code { get; set; }
            public string? Name { get; set; }
        }
    }
}
