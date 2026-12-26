# Database Schema & Entity Relationship Documentation (`schema_docs.md`)

This document describes the dual-source database architecture (**Workflow ERP / SQL Server** and **Digiwin T100 / Oracle**) used by **Asset-Checker Web** (`Asset-Checker.Backend`).

The active source is selected via `"DataSource"` in `backend/appsettings.json` (`"Workflow"` or `"T100"`), implemented through `IAssetRepository` (`WorkflowAssetRepository` and `T100AssetRepository`).

---

## 1. Field Mapping Summary (Workflow vs. T100)

| UI / DTO Field | Legacy Workflow (SQL Server) | Digiwin T100 (Oracle) | Notes |
|---|---|---|---|
| **資產編號** | `ASTMB.MB001` | `FAAH_T.FAAH003` | Unique per `FAAHENT` + `FAAH032` |
| **資產名稱** | `ASTMB.MB002` | `FAAH_T.FAAH012` | Asset description |
| **資產規格** | `ASTMB.MB003` | `FAAH_T.FAAH013` | Asset specification |
| **保管人** | `ASTMC.MC003` | `FAAH_T.FAAH025` | `VARCHAR2(20)` in T100 |
| **姓名** | `CMSMV.MV002` | `OOAG_T.OOAG011` | Joined on `OOAGENT = FAAHENT AND OOAG001 = FAAH025` |
| **保管代號** | `ASTMC.MC002` | `FAAH_T.FAAH026` | `VARCHAR2(10)` in T100 |
| **保管人部門** | `CMSME.ME002` | `OOEFL_T.OOEFL003` | Multi-language (`vi_VN` with `zh_TW` fallback) |
| **放置地點** | `ASTMC.MC006` (free text) | `FAAH_T.FAAH027` | Coded (`VARCHAR2(10)`) in T100 (e.g., `V162`) |
| **放置地點名稱** | *(empty)* | `OOCQL_T.OOCQL004` | Category `OOCQL001 = '3900'` (`vi_VN` → `zh_TW` fallback) |
| **供應廠商** | `ASTMB.MB007` | `FAAH_T.FAAH041` | Supplier / vendor code |
| **供應商簡稱** | `ASTMB.MB008` | `COALESCE(PMAAL_T.PMAAL004, PMAAL_T.PMAAL003)` | Multi-language (`vi_VN` → `zh_TW` fallback) |
| **管理區分** | `ASTMB.MB013` | `FAAH_T.FAAH029` | WF: `G/M/L/I/K`; T100 (`P206`): `G/I/P/Q` |
| **備註** | `ASTMC.MC005` | `FAAH_T.FAAH046` | `VARCHAR2(255)` in T100 |

---

## 2. Digiwin T100 Schema (Oracle — `T100AssetRepository`)

### 2.1 Core Tables

| Table | Purpose | Key Columns Used |
|---|---|---|
| `FAAH_T` | Fixed Asset Card Master | `FAAHENT`, `FAAH032` (Company/Site), `FAAH003` (Asset ID), `FAAH012`, `FAAH013`, `FAAH016` (Qty), `FAAH025` (Custodian), `FAAH026` (Dept), `FAAH027` (Location Code), `FAAH029` (Manager Type), `FAAH033` (Active Flag), `FAAH041` (Vendor), `FAAH046` (Remark), `FAAH054` (Disposal Flag), `FAAHMODDT` |
| `OOAG_T` | Employee Master | `OOAGENT`, `OOAG001` (Code), `OOAG003` (Dept Code), `OOAG011` (Full Name), `OOAGSTUS` (`'Y'` = active) |
| `OOEF_T` | Department Master | `OOEFENT`, `OOEF001` (Code), `OOEFSTUS` (`'Y'` = active) |
| `OOEFL_T` | Department Multi-language Names | `OOEFLENT`, `OOEFL001` (Code), `OOEFL002` (Language), `OOEFL003` (Name) |
| `OOCQL_T` | Common Codes / Location Master | `OOCQLENT`, `OOCQL001` (`'3900'` for locations), `OOCQL002` (Code), `OOCQL003` (Language), `OOCQL004` (Name) |
| `PMAAL_T` | Vendor Multi-language Names | `PMAALENT`, `PMAAL001` (Code), `PMAAL002` (Language), `PMAAL003` (Full Name), `PMAAL004` (Short Name) |

### 2.2 Active Asset Query & Filter

```sql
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
LEFT JOIN ooag_t e ON e.ooagent = h.faahent AND e.ooag001 = h.faah025
LEFT JOIN ooefl_t d_pref ON d_pref.ooeflent = h.faahent AND d_pref.ooefl001 = h.faah026 AND d_pref.ooefl002 = :lang
LEFT JOIN ooefl_t d_fb   ON d_fb.ooeflent   = h.faahent AND d_fb.ooefl001   = h.faah026 AND d_fb.ooefl002   = :fallbackLang
LEFT JOIN oocql_t l_pref ON l_pref.oocqlent = h.faahent AND l_pref.oocql001 = :locCat AND l_pref.oocql002 = h.faah027 AND l_pref.oocql003 = :lang
LEFT JOIN oocql_t l_fb   ON l_fb.oocqlent   = h.faahent AND l_fb.oocql001   = :locCat AND l_fb.oocql002   = h.faah027 AND l_fb.oocql003   = :fallbackLang
LEFT JOIN pmaal_t p_pref ON p_pref.pmaalent = h.faahent AND p_pref.pmaal001 = h.faah041 AND p_pref.pmaal002 = :lang
LEFT JOIN pmaal_t p_fb   ON p_fb.pmaalent   = h.faahent AND p_fb.pmaal001   = h.faah041 AND p_fb.pmaal002   = :fallbackLang
WHERE h.faahent = :ent
  AND h.faah032 = :company
  AND h.faah016 > 0
  AND h.faah033 = 'Y'
  AND NVL(h.faah054, 'N') <> 'Y'
  AND h.faah029 IS NOT NULL
ORDER BY h.faah003
OFFSET :offset ROWS FETCH NEXT :pageSize ROWS ONLY
```

> [!NOTE]
> Live active VN records in `FAAH_T` have `FAAHSTUS = 'N'` and `FAAH033 = 'Y'`, so the active filter intentionally checks `FAAH033 = 'Y'` (not `FAAHSTUS = 'Y'`).

### 2.3 T100 Update Operation (`PUT /api/assets/{id}`)

Before updating `FAAH_T`, the repository validates:
1. Max lengths: `保管人` ≤ 20, `保管代號` ≤ 10, `放置地點` ≤ 10, `備註` ≤ 255.
2. `保管人` exists in `OOAG_T` (`OOAGENT = :ent`).
3. `保管代號` exists in `OOEF_T` (`OOEFENT = :ent`, and matches `T100:DepartmentCodePrefix` if configured).
4. `放置地點` (if non-empty) exists in `OOCQL_T` (`OOCQLENT = :ent AND OOCQL001 = :locCat`, and matches `T100:LocationCodePrefix` if configured).

> [!TIP]
> Because `OOCQL_T` and `OOEF_T` are enterprise-wide tables without a site/company column, `T100:LocationCodePrefix` and `T100:DepartmentCodePrefix` (e.g., `"V"` for Vietnam `P206`) filter lookup dropdowns and validate updates to the target site. Leave them empty (`""`) to allow all codes in the enterprise.

```sql
UPDATE faah_t
SET faah025 = :custodianCode,
    faah026 = :deptCode,
    faah027 = :location,
    faah046 = :remark,
    faahmoddt = LOCALTIMESTAMP(0)
WHERE faahent = :ent
  AND faah032 = :company
  AND TRIM(faah003) = :assetId
```

---

## 3. Legacy Workflow ERP Schema (SQL Server — `WorkflowAssetRepository`)

### 3.1 Core Tables

| Table Name | Entity Class File | Description |
|---|---|---|
| `ASTMB` | `Astmb.cs` | **Asset Master Table** — Asset specifications, vendor codes, and management category flags. |
| `ASTMC` | `Astmc.cs` | **Asset Custody Table** — Custodian employee code, department code, location, quantity, and notes. |
| `CMSME` | `Cmsme.cs` | **Department Master Table** — Department codes and names. |
| `CMSMV` | `Cmsmv.cs` | **Employee Master Table** — Employee codes, full names, and department assignments. |

### 3.2 Main Asset Search Query

```sql
SELECT a.MB001 AS 資產編號,
       a.MB002 AS 資產名稱,
       a.MB003 AS 資產規格,
       b.MC003 AS 保管人,
       d.MV002 AS 姓名,
       b.MC002 AS 保管代號,
       c.ME002 AS 保管人部門,
       b.MC006 AS 放置地點,
       a.MB007 AS 供應廠商,
       a.MB008 AS 供應商簡稱,
       a.MB013 AS 管理區分,
       b.MC005 AS 備註
FROM ASTMB a
INNER JOIN ASTMC b ON a.MB001 = b.MC001
LEFT JOIN CMSME c ON b.MC002 = c.ME001
LEFT JOIN CMSMV d ON b.MC003 = d.MV001
WHERE b.MC004 > 0
  AND a.MB013 IS NOT NULL AND a.MB013 <> N''
  AND a.MB017 = N''
  AND a.MB013 NOT IN (N'P', N'A')
  AND a.MB039 = 'Y'
```

### 3.3 Workflow Update Operation (`PUT /api/assets/{id}`)

Validates `MC003` exists in `CMSMV` and `MC002` exists in `CMSME`, then executes:

```sql
UPDATE ASTMC
SET MC002 = @deptCode,
    MC003 = @custodianCode,
    MC005 = @remark,
    MC006 = @location
WHERE LTRIM(RTRIM(MC001)) = @assetId
```

---

## 4. Configuration Security Notice

All database connection strings and credentials in documentation and source control must use placeholders (e.g., `Server=YOUR_SQL_SERVER;Database=YOUR_DB;User Id=YOUR_USER;Password=YOUR_PASSWORD;` and `Data Source=YOUR_ORACLE_HOST:1521/YOUR_SERVICE;User Id=YOUR_ORACLE_USER;Password=YOUR_ORACLE_PASSWORD;`). Never include secrets or production passwords in documentation files.
