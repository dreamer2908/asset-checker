using AssetChecker.Models;
using Microsoft.EntityFrameworkCore;

namespace AssetChecker.Services
{
    internal class FilteredAssetRecord
    {
        public Astmb Astmb { get; set; } = null!;
        public Astmc Astmc { get; set; } = null!;
        public Cmsme? Cmsme { get; set; }
        public Cmsmv? Cmsmv { get; set; }
    }

    public class WorkflowAssetRepository : IAssetRepository
    {
        private readonly AppDbContext _context;
        private readonly IniSettingsService _settingsService;

        public string DataSourceName => "Workflow";
        public bool SupportsLocationLookup => false;

        public WorkflowAssetRepository(AppDbContext context, IniSettingsService settingsService)
        {
            _context = context;
            _settingsService = settingsService;
        }

        private IQueryable<FilteredAssetRecord> GetFilteredAssetQuery(string? managerType, string? assetId)
        {
            var baseQuery = from a in _context.Astmbs
                            join b in _context.Astmcs on a.Mb001 equals b.Mc001
                            join c in _context.Cmsmes on b.Mc002 equals c.Me001 into bc
                            from c in bc.DefaultIfEmpty()
                            join d in _context.Cmsmvs on b.Mc003 equals d.Mv001 into bd
                            from d in bd.DefaultIfEmpty()
                            where b.Mc004 > 0
                               && a.Mb013 != null && a.Mb013 != ""
                               && a.Mb017 == ""
                               && a.Mb013 != "P" && a.Mb013 != "A"
                               && a.Mb039 == "Y"
                            select new FilteredAssetRecord
                            {
                                Astmb = a,
                                Astmc = b,
                                Cmsme = c,
                                Cmsmv = d
                            };

            if (!string.IsNullOrWhiteSpace(managerType))
            {
                string mgr = managerType.Trim().ToUpper();
                baseQuery = baseQuery.Where(x => x.Astmb.Mb013 != null && x.Astmb.Mb013.ToUpper() == mgr);
            }

            if (!string.IsNullOrWhiteSpace(assetId))
            {
                string term = assetId.Trim();
                bool hasWildcards = term.Contains('?') || term.Contains('_') || term.Contains('*') || term.Contains('%');

                string pattern = (hasWildcards
                    ? term.Replace('?', '_').Replace('*', '%')
                    : $"%{term}%").ToLower();

                baseQuery = baseQuery.Where(x => EF.Functions.Like(x.Astmb.Mb001.Trim().ToLower(), pattern));
            }

            return baseQuery;
        }

        private async Task<List<AssetDto>> FetchAssetDtosAsync(IQueryable<FilteredAssetRecord> baseQuery, int? skip = null, int? take = null)
        {
            IQueryable<FilteredAssetRecord> queryToFetch = baseQuery.OrderBy(x => x.Astmb.Mb001);

            if (skip.HasValue)
            {
                queryToFetch = queryToFetch.Skip(skip.Value);
            }

            if (take.HasValue)
            {
                queryToFetch = queryToFetch.Take(take.Value);
            }

            var rawItems = await queryToFetch
                .Select(x => new
                {
                    Mb001 = x.Astmb.Mb001,
                    Mb002 = x.Astmb.Mb002,
                    Mb003 = x.Astmb.Mb003,
                    Mc003 = x.Astmc.Mc003,
                    Mv002 = x.Cmsmv != null ? x.Cmsmv.Mv002 : null,
                    Mc002 = x.Astmc.Mc002,
                    Me002 = x.Cmsme != null ? x.Cmsme.Me002 : null,
                    Mc006 = x.Astmc.Mc006,
                    Mb007 = x.Astmb.Mb007,
                    Mb008 = x.Astmb.Mb008,
                    Mb013 = x.Astmb.Mb013,
                    Mc005 = x.Astmc.Mc005
                })
                .ToListAsync();

            return rawItems.Select(x => new AssetDto
            {
                資產編號 = x.Mb001?.Trim() ?? "",
                資產名稱 = x.Mb002?.Trim() ?? "",
                資產規格 = x.Mb003?.Trim() ?? "",
                保管人 = x.Mc003?.Trim() ?? "",
                姓名 = x.Mv002?.Trim() ?? "",
                保管代號 = x.Mc002?.Trim() ?? "",
                保管人部門 = x.Me002?.Trim() ?? "",
                放置地點 = x.Mc006?.Trim() ?? "",
                放置地點名稱 = "",
                供應廠商 = x.Mb007?.Trim() ?? "",
                供應商簡稱 = x.Mb008?.Trim() ?? "",
                管理區分 = x.Mb013?.Trim() ?? "",
                備註 = x.Mc005?.Trim() ?? ""
            }).ToList();
        }

        public async Task<AssetsResponse> GetAssetsAsync(int page, int pageSize, string? managerType, string? assetId)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;
            int offset = (page - 1) * pageSize;

            var baseQuery = GetFilteredAssetQuery(managerType, assetId);

            int total = await baseQuery.CountAsync();
            var data = await FetchAssetDtosAsync(baseQuery, offset, pageSize);

            return new AssetsResponse
            {
                Data = data,
                Total = total
            };
        }

        public async Task<List<AssetDto>> GetAssetsForExportAsync(string? managerType, string? assetId)
        {
            var baseQuery = GetFilteredAssetQuery(managerType, assetId);
            return await FetchAssetDtosAsync(baseQuery);
        }

        public Task<List<ManagerTypeDto>> GetManagerTypesAsync()
        {
            var list = new List<ManagerTypeDto>
            {
                new() { Code = "G", Label = "Tổng Vụ - 總務" },
                new() { Code = "M", Label = "Sản xuất - 生產" },
                new() { Code = "L", Label = "Lab - 實驗室" },
                new() { Code = "I", Label = "IT - 資訊部" },
                new() { Code = "K", Label = "Khai Phá - 開發樣品" }
            };
            return Task.FromResult(list);
        }

        public async Task<List<CustodianDto>> GetCustodiansAsync(string? q, string? deptCode, int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;

            var bookmarks = _settingsService.GetBookmarkedCustodians();
            q = q?.Trim();
            deptCode = deptCode?.Trim();

            List<CustodianDto> responseList = new();

            // Always fetch ALL bookmarked custodians on page 1 and pin them to top regardless of search query
            if (page == 1 && bookmarks.Count > 0)
            {
                var bookmarkedList = await (from d in _context.Cmsmvs
                                            join c in _context.Cmsmes on d.Mv004 equals c.Me001 into dc
                                            from c in dc.DefaultIfEmpty()
                                            where bookmarks.Contains(d.Mv001.Trim())
                                            orderby d.Mv001
                                            select new CustodianDto
                                            {
                                                保管人 = d.Mv001.Trim(),
                                                姓名 = d.Mv002 != null ? d.Mv002.Trim() : "",
                                                保管代號 = d.Mv004 != null ? d.Mv004.Trim() : "",
                                                保管人部門 = c != null && c.Me002 != null ? c.Me002.Trim() : "",
                                                IsBookmarked = true
                                            }).ToListAsync();

                responseList.AddRange(bookmarkedList);
            }

            // Query matching database custodians
            var baseQuery = from d in _context.Cmsmvs
                            join c in _context.Cmsmes on d.Mv004 equals c.Me001 into dc
                            from c in dc.DefaultIfEmpty()
                            select new { d, c };

            if (!string.IsNullOrEmpty(q))
            {
                bool hasWildcards = q.Contains('?') || q.Contains('_') || q.Contains('*') || q.Contains('%');
                string pattern = (hasWildcards
                    ? q.Replace('?', '_').Replace('*', '%')
                    : $"%{q}%").ToLower();

                baseQuery = baseQuery.Where(x => EF.Functions.Like(x.d.Mv001.Trim().ToLower(), pattern) ||
                                                 (x.d.Mv002 != null && EF.Functions.Like(x.d.Mv002.Trim().ToLower(), pattern)));
            }
            else if (!string.IsNullOrEmpty(deptCode))
            {
                baseQuery = baseQuery.Where(x => x.d.Mv004 != null && x.d.Mv004.Trim() == deptCode);
            }

            int offset = (page - 1) * pageSize;
            var pageItems = await baseQuery.OrderBy(x => x.d.Mv001).Skip(offset).Take(pageSize).ToListAsync();

            List<CustodianDto> searchDtos = pageItems.Select(item => new CustodianDto
            {
                保管人 = item.d.Mv001?.Trim() ?? "",
                姓名 = item.d.Mv002?.Trim() ?? "",
                保管代號 = item.d.Mv004?.Trim() ?? "",
                保管人部門 = item.c?.Me002?.Trim() ?? "",
                IsBookmarked = bookmarks.Contains(item.d.Mv001?.Trim() ?? "")
            }).ToList();

            // Fallback rule if search results on page 1 are <= 1
            if (page == 1 && searchDtos.Count <= 1 && !string.IsNullOrEmpty(q))
            {
                string cleanTerm = q.Replace("*", "").Replace("%", "").Replace("?", "").Replace("_", "").Trim();
                var fallbackItems = await (from d in _context.Cmsmvs
                                           join c in _context.Cmsmes on d.Mv004 equals c.Me001 into dc
                                           from c in dc.DefaultIfEmpty()
                                           where d.Mv001.Trim().CompareTo(cleanTerm) >= 0
                                           orderby d.Mv001
                                           select new { d, c }).Take(10).ToListAsync();

                foreach (var item in fallbackItems)
                {
                    string code = item.d.Mv001?.Trim() ?? "";
                    if (!searchDtos.Any(s => s.保管人.Equals(code, StringComparison.OrdinalIgnoreCase)))
                    {
                        searchDtos.Add(new CustodianDto
                        {
                            保管人 = code,
                            姓名 = item.d.Mv002?.Trim() ?? "",
                            保管代號 = item.d.Mv004?.Trim() ?? "",
                            保管人部門 = item.c?.Me002?.Trim() ?? "",
                            IsBookmarked = bookmarks.Contains(code)
                        });
                    }
                }
            }

            // Append searchDtos to responseList, ensuring no duplicate custodian codes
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

            string cleanCode = code.Trim();
            return await (from d in _context.Cmsmvs
                          join c in _context.Cmsmes on d.Mv004 equals c.Me001 into dc
                          from c in dc.DefaultIfEmpty()
                          where d.Mv001.Trim() == cleanCode
                          select new CustodianDto
                          {
                              保管人 = d.Mv001.Trim(),
                              姓名 = d.Mv002 != null ? d.Mv002.Trim() : "",
                              保管代號 = d.Mv004 != null ? d.Mv004.Trim() : "",
                              保管人部門 = c != null && c.Me002 != null ? c.Me002.Trim() : ""
                          }).FirstOrDefaultAsync();
        }

        public async Task<List<DepartmentDto>> GetDepartmentsAsync(string? q, int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;

            var bookmarks = _settingsService.GetBookmarkedDepartments();
            q = q?.Trim();

            List<DepartmentDto> responseList = new();

            // Always fetch ALL bookmarked departments on page 1 and pin to top
            if (page == 1 && bookmarks.Count > 0)
            {
                var bookmarkedDepts = await _context.Cmsmes
                    .Where(c => bookmarks.Contains(c.Me001.Trim()))
                    .OrderBy(c => c.Me001)
                    .Select(c => new DepartmentDto
                    {
                        保管代號 = c.Me001.Trim(),
                        保管人部門 = c.Me002 != null ? c.Me002.Trim() : "",
                        IsBookmarked = true
                    }).ToListAsync();

                responseList.AddRange(bookmarkedDepts);
            }

            IQueryable<Cmsme> query = _context.Cmsmes;

            if (!string.IsNullOrEmpty(q))
            {
                bool hasWildcards = q.Contains('?') || q.Contains('_') || q.Contains('*') || q.Contains('%');
                string pattern = (hasWildcards
                    ? q.Replace('?', '_').Replace('*', '%')
                    : $"%{q}%").ToLower();

                query = query.Where(c => EF.Functions.Like(c.Me001.Trim().ToLower(), pattern) ||
                                         (c.Me002 != null && EF.Functions.Like(c.Me002.Trim().ToLower(), pattern)));
            }

            int offset = (page - 1) * pageSize;
            var pageItems = await query.OrderBy(c => c.Me001).Skip(offset).Take(pageSize).ToListAsync();

            var searchDtos = pageItems.Select(c => new DepartmentDto
            {
                保管代號 = c.Me001.Trim(),
                保管人部門 = c.Me002?.Trim() ?? "",
                IsBookmarked = bookmarks.Contains(c.Me001.Trim())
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

        public Task<List<LocationDto>> GetLocationsAsync(string? q, int page, int pageSize)
        {
            var bookmarks = _settingsService.GetBookmarkedLocations();
            var list = bookmarks
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .Select(loc => new LocationDto
                {
                    放置地點 = loc,
                    放置地點名稱 = "",
                    IsBookmarked = true
                })
                .ToList();

            return Task.FromResult(list);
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

            // Validation 1: 保管人 must match values from database (CMSMV)
            bool custodianValid = await _context.Cmsmvs.AnyAsync(x => x.Mv001.Trim() == custodianCode);
            if (!custodianValid)
            {
                return UpdateAssetResult.BadRequest($"保管人 ({custodianCode}) 在資料庫中不存在");
            }

            // Validation 2: 保管代號 must match values from database (CMSME)
            bool deptValid = await _context.Cmsmes.AnyAsync(x => x.Me001.Trim() == deptCode);
            if (!deptValid)
            {
                return UpdateAssetResult.BadRequest($"保管代號 ({deptCode}) 在資料庫中不存在");
            }

            string location = req.放置地點?.Trim() ?? "";
            string remark = req.備註?.Trim() ?? "";

            // Write ONLY the minimum changes (MC002, MC003, MC005, MC006 in ASTMC table)
            int rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE ASTMC SET MC002 = {deptCode}, MC003 = {custodianCode}, MC005 = {remark}, MC006 = {location} WHERE LTRIM(RTRIM(MC001)) = {cleanAssetId}");

            if (rowsAffected == 0)
            {
                return UpdateAssetResult.NotFound($"找不到資產編號 ({cleanAssetId}) 的保管記錄");
            }

            return UpdateAssetResult.Ok();
        }
    }
}
