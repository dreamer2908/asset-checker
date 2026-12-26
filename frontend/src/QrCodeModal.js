import React, { useMemo, useEffect, useState } from 'react';
import { generateAssetQr, buildQrSvgProps } from './utils/assetQr';

function wrapCaptionText(ctx, text, maxWidth) {
  const lines = [];
  let current = '';

  for (let i = 0; i < text.length; i += 1) {
    const ch = text[i];
    const candidate = current + ch;
    if (ctx.measureText(candidate).width > maxWidth && current.length > 0) {
      lines.push(current);
      current = ch;
    } else {
      current = candidate;
    }
  }

  if (current) {
    lines.push(current);
  }
  return lines;
}

function QrCodeModal({ asset, dataSource, companyName, onClose }) {
  const [copied, setCopied] = useState(false);

  const assetCode = asset?.資產編號;
  const assetName = asset?.資產名稱 || '';

  const result = useMemo(
    () =>
      generateAssetQr({
        assetCode,
        dataSource,
        companyName,
      }),
    [assetCode, dataSource, companyName]
  );

  const svgProps = useMemo(() => {
    if (!result.ok || !result.modules) return null;
    return buildQrSvgProps(result.modules, 4);
  }, [result]);

  useEffect(() => {
    const handleKeyDown = (e) => {
      if (e.key === 'Escape') {
        onClose();
      }
    };
    document.addEventListener('keydown', handleKeyDown);
    return () => document.removeEventListener('keydown', handleKeyDown);
  }, [onClose]);

  const handleBackdropClick = (e) => {
    if (e.target === e.currentTarget) {
      onClose();
    }
  };

  const handleCopyText = async () => {
    if (!result.ok || !result.text) return;
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(result.text);
        setCopied(true);
        setTimeout(() => setCopied(false), 2000);
      }
    } catch (err) {
      console.error('Failed to copy QR text:', err);
    }
  };

  const handleDownloadPng = () => {
    if (!result.ok || !result.modules) return;

    const quietZone = 4;
    const moduleScale = 10;
    const qrSize = result.modules.size;
    const qrPixelSize = (qrSize + quietZone * 2) * moduleScale;
    const paddingX = 24;
    const paddingTop = 20;
    const paddingBottom = 20;
    const lineHeight = 20;
    const captionGap = 10;
    const canvasWidth = Math.max(qrPixelSize + paddingX * 2, 360);

    const canvas = document.createElement('canvas');
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    const fontSpec = '600 14px monospace';
    ctx.font = fontSpec;
    const maxTextWidth = canvasWidth - paddingX * 2;
    const captionLines = wrapCaptionText(ctx, result.text, maxTextWidth);
    const captionHeight = captionLines.length * lineHeight;
    const canvasHeight = paddingTop + qrPixelSize + captionGap + captionHeight + paddingBottom;

    canvas.width = canvasWidth;
    canvas.height = canvasHeight;

    ctx.fillStyle = '#ffffff';
    ctx.fillRect(0, 0, canvas.width, canvas.height);

    const qrOffsetX = Math.floor((canvasWidth - qrPixelSize) / 2);
    const qrOffsetY = paddingTop;

    ctx.fillStyle = '#000000';
    for (let row = 0; row < qrSize; row += 1) {
      for (let col = 0; col < qrSize; col += 1) {
        if (result.modules.get(row, col)) {
          ctx.fillRect(
            qrOffsetX + (col + quietZone) * moduleScale,
            qrOffsetY + (row + quietZone) * moduleScale,
            moduleScale,
            moduleScale
          );
        }
      }
    }

    ctx.font = fontSpec;
    ctx.fillStyle = '#212529';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'top';

    const textStartY = qrOffsetY + qrPixelSize + captionGap;
    captionLines.forEach((line, index) => {
      ctx.fillText(line, canvasWidth / 2, textStartY + index * lineHeight);
    });

    const safeFileName = (result.text && assetCode ? String(assetCode).trim() : 'asset')
      .replace(/[^A-Za-z0-9_-]/g, '_');
    const link = document.createElement('a');
    link.href = canvas.toDataURL('image/png');
    link.download = `${safeFileName || 'asset'}_qr.png`;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
  };

  const displayAssetCode =
    typeof assetCode === 'string' && assetCode.trim() ? assetCode.trim() : '(無編號)';

  return (
    <div
      className="modal show d-block"
      tabIndex="-1"
      role="dialog"
      aria-modal="true"
      aria-labelledby="qr-modal-title"
      style={{ backgroundColor: 'rgba(0,0,0,0.5)' }}
      onClick={handleBackdropClick}
    >
      <div className="modal-dialog modal-dialog-centered">
        <div className="modal-content shadow-lg">
          <div className="modal-header bg-primary text-white">
            <h5 className="modal-title" id="qr-modal-title">
              資產 QR Code – {displayAssetCode}
            </h5>
            <button
              type="button"
              className="btn-close btn-close-white"
              aria-label="關閉"
              onClick={onClose}
            ></button>
          </div>

          <div className="modal-body">
            <div className="small text-muted mb-3">
              {assetName && (
                <div>
                  <span className="fw-semibold">資產名稱：</span>
                  {assetName}
                </div>
              )}
              <div>
                <span className="fw-semibold">資料來源：</span>
                {result.spec ? result.spec.dataSource : dataSource || '(未指定)'}
              </div>
              {result.spec && (
                <div>
                  <span className="fw-semibold">QR 規格：</span>
                  Version {result.spec.version} / EC Level {result.spec.errorCorrectionLevel}
                </div>
              )}
            </div>

            {!result.ok ? (
              <>
                <div className="alert alert-danger mb-2" role="alert">
                  ⚠️ {result.error}
                </div>
                {result.text && (
                  <div className="p-2 bg-light border rounded small font-monospace text-break text-muted">
                    {result.text}
                  </div>
                )}
              </>
            ) : (
              <>
                {result.warnings.length > 0 && (
                  <div className="alert alert-warning py-2 small mb-3" role="alert">
                    {result.warnings.map((warning, idx) => (
                      <div key={idx}>⚠️ {warning}</div>
                    ))}
                  </div>
                )}

                <figure className="d-flex flex-column align-items-center mb-0">
                  <div className="p-2 bg-white border rounded shadow-sm">
                    <svg
                      role="img"
                      aria-label={`QR Code: ${result.text}`}
                      width={240}
                      height={240}
                      viewBox={svgProps.viewBox}
                      shapeRendering="crispEdges"
                      xmlns="http://www.w3.org/2000/svg"
                    >
                      <rect
                        width={svgProps.dimension}
                        height={svgProps.dimension}
                        fill="#ffffff"
                      />
                      <path d={svgProps.path} fill="#000000" />
                    </svg>
                  </div>
                  <figcaption
                    data-testid="qr-caption"
                    className="mt-3 px-2 font-monospace fw-semibold text-dark text-break text-center user-select-all"
                  >
                    {result.text}
                  </figcaption>
                </figure>
              </>
            )}
          </div>

          <div className="modal-footer bg-light">
            {result.ok && (
              <>
                <button
                  type="button"
                  className="btn btn-outline-secondary"
                  onClick={handleCopyText}
                >
                  {copied ? '已複製' : '複製文字'}
                </button>
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={handleDownloadPng}
                >
                  下載 PNG
                </button>
              </>
            )}
            <button type="button" className="btn btn-secondary" onClick={onClose}>
              關閉
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}

export default QrCodeModal;
