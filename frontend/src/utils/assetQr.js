import QRCode from 'qrcode';

export const DEFAULT_COMPANY_NAME = 'STARITE INTERNATIONAL VIET NAM LTD';
export const EXPECTED_ASSET_CODE_LENGTH = 14;

export const QR_SPECS = {
  T100: {
    dataSource: 'T100',
    version: 2,
    errorCorrectionLevel: 'H',
    maxNumeric: 34,
    maxAlphanumeric: 20,
    maxByte: 14,
  },
  Workflow: {
    dataSource: 'Workflow',
    version: 3,
    errorCorrectionLevel: 'L',
    maxNumeric: 127,
    maxAlphanumeric: 77,
    maxByte: 53,
  },
};

const NUMERIC_REGEX = /^[0-9]+$/;
const ALPHANUMERIC_REGEX = /^[0-9A-Z $%*+\-./:]+$/;
const PRINTABLE_ASCII_NO_SPACE_REGEX = /^[\x21-\x7E]+$/;

/**
 * Returns true if the string contains ASCII control characters (0x00-0x1F or 0x7F).
 */
export function hasControlChars(str) {
  for (let i = 0; i < str.length; i += 1) {
    const code = str.charCodeAt(i);
    if (code <= 0x1f || code === 0x7f) return true;
  }
  return false;
}

/**
 * Returns true if the string contains any unpaired UTF-16 surrogate code units.
 */
export function hasLoneSurrogate(str) {
  for (let i = 0; i < str.length; i += 1) {
    const code = str.charCodeAt(i);
    if (code >= 0xd800 && code <= 0xdbff) {
      if (i + 1 >= str.length) return true;
      const next = str.charCodeAt(i + 1);
      if (next < 0xdc00 || next > 0xdfff) return true;
      i += 1;
    } else if (code >= 0xdc00 && code <= 0xdfff) {
      return true;
    }
  }
  return false;
}

/**
 * Encodes a JavaScript string into UTF-8 bytes without relying on global TextEncoder.
 */
export function encodeUtf8Bytes(str) {
  const bytes = [];
  for (let i = 0; i < str.length; i += 1) {
    let code = str.charCodeAt(i);
    if (code <= 0x7f) {
      bytes.push(code);
    } else if (code <= 0x7ff) {
      bytes.push(0xc0 | (code >> 6), 0x80 | (code & 0x3f));
    } else if (code >= 0xd800 && code <= 0xdbff) {
      if (i + 1 < str.length) {
        const next = str.charCodeAt(i + 1);
        if (next >= 0xdc00 && next <= 0xdfff) {
          code = 0x10000 + ((code - 0xd800) << 10) + (next - 0xdc00);
          bytes.push(
            0xf0 | (code >> 18),
            0x80 | ((code >> 12) & 0x3f),
            0x80 | ((code >> 6) & 0x3f),
            0x80 | (code & 0x3f)
          );
          i += 1;
          continue;
        }
      }
      bytes.push(0xef, 0xbf, 0xbd);
    } else {
      bytes.push(
        0xe0 | (code >> 12),
        0x80 | ((code >> 6) & 0x3f),
        0x80 | (code & 0x3f)
      );
    }
  }
  return new Uint8Array(bytes);
}

/**
 * Calculates the UTF-8 byte length of a string without relying on global TextEncoder.
 */
export function getUtf8ByteLength(str) {
  return encodeUtf8Bytes(str).length;
}

/**
 * Detects the most compact standard QR encoding mode for the given text.
 */
export function detectQrEncodingMode(text) {
  if (NUMERIC_REGEX.test(text)) return 'numeric';
  if (ALPHANUMERIC_REGEX.test(text)) return 'alphanumeric';
  return 'byte';
}

function normalizeDataSource(dataSource) {
  if (typeof dataSource !== 'string') return null;
  const trimmed = dataSource.trim().toLowerCase();
  if (trimmed === 't100') return 'T100';
  if (trimmed === 'workflow') return 'Workflow';
  return null;
}

function getCapacityForMode(spec, mode) {
  if (mode === 'numeric') return spec.maxNumeric;
  if (mode === 'alphanumeric') return spec.maxAlphanumeric;
  return spec.maxByte;
}

function getModeLabel(mode) {
  if (mode === 'numeric') return { name: 'Numeric (數字)', unit: '字元' };
  if (mode === 'alphanumeric') return { name: 'Alphanumeric (英數)', unit: '字元' };
  return { name: 'Byte (位元組)', unit: 'bytes' };
}

/**
 * Validates the asset QR payload and generates the QR matrix using the
 * fixed Version and Error Correction Level required for the active data source.
 */
export function generateAssetQr({ assetCode, dataSource, companyName }) {
  const warnings = [];
  const normalizedSource = normalizeDataSource(dataSource);

  if (!normalizedSource) {
    return {
      ok: false,
      error: `不支援的資料來源：${dataSource == null || dataSource === '' ? '(未指定)' : String(dataSource)}`,
      text: '',
      spec: null,
      warnings,
    };
  }

  const spec = QR_SPECS[normalizedSource];

  if (typeof assetCode !== 'string') {
    return {
      ok: false,
      error: '資產編號格式無效（不可為空或非文字）。',
      text: '',
      spec,
      warnings,
    };
  }

  const trimmedAssetCode = assetCode.trim();
  if (!trimmedAssetCode) {
    return {
      ok: false,
      error: '資產編號不可為空白。',
      text: '',
      spec,
      warnings,
    };
  }

  if (hasControlChars(trimmedAssetCode) || hasLoneSurrogate(trimmedAssetCode)) {
    return {
      ok: false,
      error: '資產編號包含無效的控制字元或非法編碼字元。',
      text: trimmedAssetCode,
      spec,
      warnings,
    };
  }

  if (/\s/.test(trimmedAssetCode)) {
    return {
      ok: false,
      error: '資產編號不可包含空白字元。',
      text: trimmedAssetCode,
      spec,
      warnings,
    };
  }

  if (!PRINTABLE_ASCII_NO_SPACE_REGEX.test(trimmedAssetCode)) {
    return {
      ok: false,
      error: '資產編號只能包含可見的 ASCII 字元（不可包含中文或特殊非 ASCII 字元）。',
      text: trimmedAssetCode,
      spec,
      warnings,
    };
  }

  let text = trimmedAssetCode;

  if (normalizedSource === 'Workflow') {
    const resolvedCompanyName =
      companyName === undefined || companyName === null
        ? DEFAULT_COMPANY_NAME
        : companyName;

    if (typeof resolvedCompanyName !== 'string' || resolvedCompanyName.trim().length === 0) {
      return {
        ok: false,
        error: 'Workflow 公司名稱設定無效（不可為空白）。',
        text: trimmedAssetCode,
        spec,
        warnings,
      };
    }

    if (hasControlChars(resolvedCompanyName) || hasLoneSurrogate(resolvedCompanyName)) {
      return {
        ok: false,
        error: 'Workflow 公司名稱包含無效的控制字元或非法編碼字元。',
        text: `${resolvedCompanyName}${trimmedAssetCode}`,
        spec,
        warnings,
      };
    }

    text = `${resolvedCompanyName}${trimmedAssetCode}`;

    if (trimmedAssetCode.length !== EXPECTED_ASSET_CODE_LENGTH) {
      const expectedTotal = resolvedCompanyName.length + EXPECTED_ASSET_CODE_LENGTH;
      warnings.push(
        `資產編號長度為 ${trimmedAssetCode.length} 字元（預期固定 ${EXPECTED_ASSET_CODE_LENGTH} 字元）；總內容長度為 ${text.length} 字元（預期 ${expectedTotal} 字元）。`
      );
    }
  } else if (trimmedAssetCode.length !== EXPECTED_ASSET_CODE_LENGTH) {
    warnings.push(
      `資產編號長度為 ${trimmedAssetCode.length} 字元（預期固定 ${EXPECTED_ASSET_CODE_LENGTH} 字元）。`
    );
  }

  const mode = detectQrEncodingMode(text);
  const utf8Bytes = mode === 'byte' ? encodeUtf8Bytes(text) : null;
  const length = mode === 'byte' ? utf8Bytes.length : text.length;
  const maxCapacity = getCapacityForMode(spec, mode);

  if (length > maxCapacity) {
    const { name: modeName, unit } = getModeLabel(mode);
    return {
      ok: false,
      error: `文字內容超出 QR Code 容量限制：目前為 ${length} ${unit}（${modeName}），但 ${spec.dataSource} 使用的 QR Version ${spec.version}（EC Level ${spec.errorCorrectionLevel}）最大容量為 ${maxCapacity} ${unit}。`,
      text,
      spec,
      mode,
      length,
      maxCapacity,
      warnings,
    };
  }

  try {
    const qrInput = mode === 'byte' ? [{ data: utf8Bytes, mode: 'byte' }] : text;
    const qr = QRCode.create(qrInput, {
      version: spec.version,
      errorCorrectionLevel: spec.errorCorrectionLevel,
    });

    if (qr.version !== spec.version) {
      return {
        ok: false,
        error: `產生的 QR Code 版本不符合規格：實際為 Version ${qr.version}，預期為 Version ${spec.version}（EC Level ${spec.errorCorrectionLevel}）。`,
        text,
        spec,
        mode,
        length,
        maxCapacity,
        warnings,
      };
    }

    return {
      ok: true,
      text,
      spec,
      mode,
      length,
      maxCapacity,
      version: qr.version,
      errorCorrectionLevel: spec.errorCorrectionLevel,
      moduleCount: qr.modules.size,
      modules: qr.modules,
      warnings,
      error: null,
    };
  } catch (err) {
    return {
      ok: false,
      error: `無法產生 QR Code（Version ${spec.version}, EC Level ${spec.errorCorrectionLevel}）：${err?.message || '未知錯誤'}`,
      text,
      spec,
      mode,
      length,
      maxCapacity,
      warnings,
    };
  }
}

/**
 * Builds SVG viewBox and path data for rendering a QR matrix with crisp edges.
 */
export function buildQrSvgProps(modules, quietZone = 4) {
  const size = modules.size;
  const dimension = size + quietZone * 2;
  const pathParts = [];

  for (let row = 0; row < size; row += 1) {
    for (let col = 0; col < size; col += 1) {
      if (modules.get(row, col)) {
        pathParts.push(`M${col + quietZone},${row + quietZone}h1v1h-1z`);
      }
    }
  }

  return {
    dimension,
    viewBox: `0 0 ${dimension} ${dimension}`,
    path: pathParts.join(''),
  };
}
