import React, { useState, useEffect, useCallback, useRef } from 'react';
import axios from 'axios';
import jsQR from 'jsqr';
import EditAssetModal from './EditAssetModal';
import QrCodeModal from './QrCodeModal';
import { DEFAULT_COMPANY_NAME } from './utils/assetQr';

function App() {
  const [assets, setAssets] = useState([]);
  const [managerType, setManagerType] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize] = useState(20);
  const [total, setTotal] = useState(0);
  const [assetId, setAssetId] = useState('');

  const [editingAsset, setEditingAsset] = useState(null);
  const [qrAsset, setQrAsset] = useState(null);
  const [qrStatus, setQrStatus] = useState(''); // '', 'scanning', 'ok', 'error'
  const [appConfig, setAppConfig] = useState({
    dataSource: 'Workflow',
    supportsLocationLookup: false,
    companyName: DEFAULT_COMPANY_NAME,
  });
  const [managerTypes, setManagerTypes] = useState([
    { code: 'G', label: 'Tổng Vụ - 總務' },
    { code: 'M', label: 'Sản xuất - 生產' },
    { code: 'L', label: 'Lab - 實驗室' },
    { code: 'I', label: 'IT - 資訊部' },
    { code: 'K', label: 'Khai Phá - 開發樣品' },
  ]);
  const qrInputRef = useRef(null);

  // Extract 資產編號 from QR payload (supports both legacy Workflow and T100 QR formats).
  // Legacy Workflow QR: company prefix + <letter><2-digit-year>-<1 or 2><letter><3-digit>-<4-digit>
  // T100 QR: asset ID directly as the QR text content
  const extractAssetId = (qrData) => {
    const trimmed = (qrData || '').trim();
    const match = trimmed.match(/[A-Z]\d{2}-[12][A-Z]\d{3}-\d{4}/i);
    if (match) return match[0].toUpperCase();
    if (/^[A-Za-z0-9_-]{3,20}$/.test(trimmed)) return trimmed;
    return null;
  };

  const handleQrFile = (e) => {
    const file = e.target.files[0];
    // Reset value so the same file can be chosen again next time
    e.target.value = '';
    if (!file) return;

    setQrStatus('scanning');
    const reader = new FileReader();
    reader.onload = (ev) => {
      const img = new Image();
      img.onload = () => {
        const canvas = document.createElement('canvas');
        canvas.width = img.width;
        canvas.height = img.height;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(img, 0, 0);
        const imageData = ctx.getImageData(0, 0, canvas.width, canvas.height);
        const code = jsQR(imageData.data, imageData.width, imageData.height);
        if (!code) {
          setQrStatus('error');
          setTimeout(() => setQrStatus(''), 3000);
          return;
        }
        const assetIdFound = extractAssetId(code.data);
        if (!assetIdFound) {
          setQrStatus('error');
          setTimeout(() => setQrStatus(''), 3000);
          return;
        }
        setQrStatus('ok');
        setPage(1);
        setAssetId(assetIdFound);
        setTimeout(() => setQrStatus(''), 3000);
      };
      img.onerror = () => {
        setQrStatus('error');
        setTimeout(() => setQrStatus(''), 3000);
      };
      img.src = ev.target.result;
    };
    reader.readAsDataURL(file);
  };

  const fetchAssets = useCallback(async () => {
    try {
      const res = await axios.get(`/assets`, {
        params: { managerType, page, pageSize, assetId }
      });
      setAssets(res.data.data);
      setTotal(res.data.total);
    } catch (err) {
      console.error(err);
    }
  }, [managerType, page, pageSize, assetId]);

  useEffect(() => {
    axios.get('/api/config')
      .then((res) => {
        if (res.data) {
          setAppConfig({
            dataSource: res.data.dataSource || 'Workflow',
            supportsLocationLookup: Boolean(res.data.supportsLocationLookup),
            companyName:
              typeof res.data.companyName === 'string'
                ? res.data.companyName
                : DEFAULT_COMPANY_NAME,
          });
        }
      })
      .catch((err) => console.error('Error fetching config:', err));

    axios.get('/api/manager-types')
      .then((res) => {
        if (Array.isArray(res.data) && res.data.length > 0) {
          setManagerTypes(res.data);
        }
      })
      .catch((err) => console.error('Error fetching manager types:', err));
  }, []);

  useEffect(() => {
    fetchAssets();
  }, [fetchAssets]);

  const totalPages = Math.ceil(total / pageSize) || 1;

  const columnHeaders = [
    "操作", "資產編號", "資產名稱", "資產規格", "保管人", "姓名", "保管代號",
    "保管人部門", "放置地點", "供應廠商", "供應商簡稱",
    "管理區分", "備註"
  ];

  return (
    <div style={{ padding: 20 }}>
      <div className="navbar">
        <div className="nav-logo d-flex align-items-center">
          <a href="/assets">
            <img alt="Logo" className="logo-image me-2" src="/logo-removebg-preview.a734f6a9c60e6d061827.jpg" />
          </a>
        </div>
      </div>
      <h1>資產管理 – 查詢頁面</h1>

      {/* Dropdown + Export button trên cùng 1 hàng */}
      <div className="row align-items-end mb-3">
        {/* Dropdown 管理區分 */}
        <div className="col-md-4">
          <label className="form-label">管理區分:</label>
          <select
            className="form-select"
            value={managerType}
            onChange={(e) => {
              setPage(1);
              setManagerType(e.target.value);
            }}
          >
            <option value="">-- Tất cả --</option>
            {managerTypes.map((mt) => (
              <option key={mt.code} value={mt.code}>{mt.label}</option>
            ))}
          </select>
        </div>

        {/* Tìm kiếm theo 資產編號 */}
        <div className="col-md-4">
          <label className="form-label">資產編號:</label>
          <div className="input-group">
            <input
              type="text"
              className="form-control"
              placeholder="輸入資產編號"
              value={assetId}
              onChange={(e) => {
                setPage(1);
                setAssetId(e.target.value);
              }}
            />
            {assetId && (
              <button
                className="btn btn-outline-secondary"
                type="button"
                title="清除資產編號"
                onClick={() => {
                  setAssetId('');
                  setPage(1);
                }}
              >
                ✕
              </button>
            )}
            {/* Hidden file input for QR scanning */}
            <input
              ref={qrInputRef}
              type="file"
              accept="image/*"
              capture="environment"
              style={{ display: 'none' }}
              onChange={handleQrFile}
            />
            <button
              className={`btn ${
                qrStatus === 'ok' ? 'btn-success' :
                qrStatus === 'error' ? 'btn-danger' :
                qrStatus === 'scanning' ? 'btn-warning' :
                'btn-outline-secondary'
              }`}
              type="button"
              title="掃描 QR Code"
              onClick={() => qrInputRef.current && qrInputRef.current.click()}
              disabled={qrStatus === 'scanning'}
            >
              {qrStatus === 'scanning' ? '⏳' :
               qrStatus === 'ok' ? '✅' :
               qrStatus === 'error' ? '❌' :
               '📷'}
            </button>
          </div>
        </div>

        {/* Nút Export Excel */}
        <div className="col-md-2">
          <button
            className="btn btn-success mt-3"
            onClick={() => {
              const link = document.createElement('a');
              let query = [];
              if (managerType) query.push(`managerType=${encodeURIComponent(managerType)}`);
              if (assetId) query.push(`assetId=${encodeURIComponent(assetId)}`);
              const queryString = query.length > 0 ? `?${query.join('&')}` : '';
              link.href = `/api/export${queryString}`;
              link.setAttribute('download', `assets_${managerType || 'ALL'}.xlsx`);
              document.body.appendChild(link);
              link.click();
              document.body.removeChild(link);
            }}
          >
            匯出 Excel
          </button>
        </div>
      </div>

      {/* Bảng dữ liệu */}
      <div className="table-responsive">
        <table className="table table-primary table-bordered table-striped align-middle">
          <thead>
            <tr>
              {columnHeaders.map(h => <th key={h}>{h}</th>)}
            </tr>
          </thead>
          <tbody>
            {assets.map((row, i) => (
              <tr key={i}>
                <td className="text-nowrap">
                  <div className="d-flex flex-column gap-1">
                    <button
                      className="btn btn-sm btn-primary"
                      onClick={() => setEditingAsset(row)}
                    >
                      編輯
                    </button>
                    <button
                      className="btn btn-sm btn-outline-dark"
                      type="button"
                      title="產生 QR Code"
                      onClick={() => setQrAsset(row)}
                    >
                      QR Code
                    </button>
                  </div>
                </td>
                <td>{row.資產編號}</td>
                <td>{row.資產名稱}</td>
                <td>{row.資產規格}</td>
                <td>{row.保管人}</td>
                <td>{row.姓名}</td>
                <td>{row.保管代號}</td>
                <td>{row.保管人部門}</td>
                <td>
                  {row.放置地點}
                  {row.放置地點名稱 ? ` (${row.放置地點名稱})` : ''}
                </td>
                <td>{row.供應廠商}</td>
                <td>{row.供應商簡稱}</td>
                <td>{row.管理區分}</td>
                <td>{row.備註}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {/* Phân trang */}
      <div className="d-flex align-items-center mt-3">
        <button className="btn btn-outline-primary me-2" onClick={() => setPage(p => Math.max(1, p - 1))} disabled={page === 1}>
          ⬅️ Trang trước 上一頁
        </button>
        <span className="me-2">Trang {page} / {totalPages}</span>
        <button className="btn btn-outline-primary" onClick={() => setPage(p => Math.min(totalPages, p + 1))} disabled={page === totalPages}>
          ➡️ Trang sau 下一頁
        </button>
      </div>

      {/* Edit Modal */}
      {editingAsset && (
        <EditAssetModal
          asset={editingAsset}
          supportsLocationLookup={appConfig.supportsLocationLookup}
          onClose={() => setEditingAsset(null)}
          onSaved={() => {
            setEditingAsset(null);
            fetchAssets();
          }}
        />
      )}

      {/* QR Code Modal */}
      {qrAsset && (
        <QrCodeModal
          asset={qrAsset}
          dataSource={appConfig.dataSource}
          companyName={appConfig.companyName}
          onClose={() => setQrAsset(null)}
        />
      )}
    </div>
  );
}

export default App;
