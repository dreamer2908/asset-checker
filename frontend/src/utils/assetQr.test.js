import jsQR from 'jsqr';
import {
  DEFAULT_COMPANY_NAME,
  generateAssetQr,
  detectQrEncodingMode,
  getUtf8ByteLength,
  buildQrSvgProps,
} from './assetQr';

function decodeQrModulesWithJsQr(modules, quietZone = 4, scale = 4) {
  const qrSize = modules.size;
  const totalModules = qrSize + quietZone * 2;
  const width = totalModules * scale;
  const height = width;
  const rgba = new Uint8ClampedArray(width * height * 4);

  rgba.fill(255);

  for (let row = 0; row < qrSize; row += 1) {
    for (let col = 0; col < qrSize; col += 1) {
      if (modules.get(row, col)) {
        const startX = (col + quietZone) * scale;
        const startY = (row + quietZone) * scale;
        for (let dy = 0; dy < scale; dy += 1) {
          for (let dx = 0; dx < scale; dx += 1) {
            const idx = ((startY + dy) * width + (startX + dx)) * 4;
            rgba[idx] = 0;
            rgba[idx + 1] = 0;
            rgba[idx + 2] = 0;
            rgba[idx + 3] = 255;
          }
        }
      }
    }
  }

  return jsQR(rgba, width, height);
}

describe('assetQr helpers', () => {
  test('detectQrEncodingMode detects numeric, alphanumeric, and byte modes', () => {
    expect(detectQrEncodingMode('1234567890')).toBe('numeric');
    expect(detectQrEncodingMode('V26-1C101-0014')).toBe('alphanumeric');
    expect(detectQrEncodingMode('STARITE INTERNATIONAL VIET NAM LTDV26-1C101-0014')).toBe('alphanumeric');
    expect(detectQrEncodingMode('v26-1c101-0014')).toBe('byte');
    expect(detectQrEncodingMode('資產')).toBe('byte');
  });

  test('getUtf8ByteLength counts ASCII and multibyte UTF-8 characters', () => {
    expect(getUtf8ByteLength('V26-1C101-0014')).toBe(14);
    expect(getUtf8ByteLength('資產')).toBe(6);
    expect(getUtf8ByteLength('😀')).toBe(4);
  });
});

describe('generateAssetQr - T100', () => {
  test('generates Version 2 EC Level H QR for valid 14-char asset code and round-trips with jsQR', () => {
    const res = generateAssetQr({
      assetCode: 'V26-1C101-0014',
      dataSource: 'T100',
    });

    expect(res.ok).toBe(true);
    expect(res.text).toBe('V26-1C101-0014');
    expect(res.version).toBe(2);
    expect(res.errorCorrectionLevel).toBe('H');
    expect(res.moduleCount).toBe(25);
    expect(res.mode).toBe('alphanumeric');
    expect(res.warnings).toEqual([]);

    const decoded = decodeQrModulesWithJsQr(res.modules);
    expect(decoded).not.toBeNull();
    expect(decoded.data).toBe('V26-1C101-0014');

    const svg = buildQrSvgProps(res.modules, 4);
    expect(svg.dimension).toBe(33);
    expect(svg.viewBox).toBe('0 0 33 33');
    expect(svg.path.length).toBeGreaterThan(0);
  });

  test('supports 14-char lowercase asset code in byte mode within capacity', () => {
    const res = generateAssetQr({
      assetCode: 'v26-1c101-0014',
      dataSource: 'T100',
    });

    expect(res.ok).toBe(true);
    expect(res.version).toBe(2);
    expect(res.errorCorrectionLevel).toBe('H');
    expect(res.mode).toBe('byte');
    expect(res.length).toBe(14);
    expect(res.maxCapacity).toBe(14);
    expect(res.warnings).toEqual([]);

    const decoded = decodeQrModulesWithJsQr(res.modules);
    expect(decoded).not.toBeNull();
    expect(decoded.data).toBe('v26-1c101-0014');
  });

  test('warns but still generates when asset code length differs from 14 but fits Version 2 H', () => {
    const shorter = generateAssetQr({
      assetCode: 'V26-1C101-001',
      dataSource: 'T100',
    });
    expect(shorter.ok).toBe(true);
    expect(shorter.version).toBe(2);
    expect(shorter.warnings.length).toBeGreaterThan(0);
    expect(decodeQrModulesWithJsQr(shorter.modules).data).toBe('V26-1C101-001');

    const longer = generateAssetQr({
      assetCode: 'V26-1C101-001400',
      dataSource: 'T100',
    });
    expect(longer.ok).toBe(true);
    expect(longer.version).toBe(2);
    expect(longer.warnings.length).toBeGreaterThan(0);
    expect(decodeQrModulesWithJsQr(longer.modules).data).toBe('V26-1C101-001400');
  });

  test('rejects asset codes exceeding Version 2 H capacity', () => {
    const tooLongAlpha = generateAssetQr({
      assetCode: 'ABCDEFGHIJKLMNOPQRSTU', // 21 uppercase chars (> 20)
      dataSource: 'T100',
    });
    expect(tooLongAlpha.ok).toBe(false);
    expect(tooLongAlpha.error).toContain('超出 QR Code 容量限制');

    const tooLongByte = generateAssetQr({
      assetCode: 'abcdefghijklmno', // 15 lowercase chars (> 14 bytes)
      dataSource: 'T100',
    });
    expect(tooLongByte.ok).toBe(false);
    expect(tooLongByte.error).toContain('超出 QR Code 容量限制');
  });

  test.each([
    ['empty string', ''],
    ['whitespace only', '   '],
    ['null', null],
    ['undefined', undefined],
    ['control char', 'V26-1C101\n0014'],
    ['internal space', 'V26 1C101 0014'],
    ['non-ASCII characters', 'V26-資產-0014'],
  ])('rejects invalid T100 assetCode (%s)', (_label, value) => {
    const res = generateAssetQr({ assetCode: value, dataSource: 'T100' });
    expect(res.ok).toBe(false);
    expect(res.error).toBeTruthy();
  });
});

describe('generateAssetQr - Workflow', () => {
  test('generates Version 3 EC Level L QR with default company name and round-trips with jsQR', () => {
    const expectedText = `${DEFAULT_COMPANY_NAME}V26-1C101-0014`;
    const res = generateAssetQr({
      assetCode: 'V26-1C101-0014',
      dataSource: 'Workflow',
    });

    expect(res.ok).toBe(true);
    expect(res.text).toBe(expectedText);
    expect(res.version).toBe(3);
    expect(res.errorCorrectionLevel).toBe('L');
    expect(res.moduleCount).toBe(29);
    expect(res.warnings).toEqual([]);

    const decoded = decodeQrModulesWithJsQr(res.modules);
    expect(decoded).not.toBeNull();
    expect(decoded.data).toBe(expectedText);
  });

  test('uses custom company name when provided', () => {
    const res = generateAssetQr({
      assetCode: 'V26-1C101-0014',
      dataSource: 'Workflow',
      companyName: 'ACME CORP ',
    });

    expect(res.ok).toBe(true);
    expect(res.text).toBe('ACME CORP V26-1C101-0014');
    expect(res.version).toBe(3);
    expect(decodeQrModulesWithJsQr(res.modules).data).toBe('ACME CORP V26-1C101-0014');
  });

  test('supports byte mode payload within 53 UTF-8 bytes', () => {
    const company = 'starite international viet nam ltd'; // 34 bytes
    const res = generateAssetQr({
      assetCode: 'V26-1C101-0014', // 14 bytes -> total 48 bytes <= 53
      dataSource: 'Workflow',
      companyName: company,
    });

    expect(res.ok).toBe(true);
    expect(res.mode).toBe('byte');
    expect(res.length).toBe(48);
    expect(res.maxCapacity).toBe(53);
    expect(res.version).toBe(3);
    expect(decodeQrModulesWithJsQr(res.modules).data).toBe(`${company}V26-1C101-0014`);
  });

  test('rejects explicitly empty, whitespace, or control-char companyName', () => {
    expect(
      generateAssetQr({ assetCode: 'V26-1C101-0014', dataSource: 'Workflow', companyName: '' }).ok
    ).toBe(false);
    expect(
      generateAssetQr({ assetCode: 'V26-1C101-0014', dataSource: 'Workflow', companyName: '   ' }).ok
    ).toBe(false);
    expect(
      generateAssetQr({ assetCode: 'V26-1C101-0014', dataSource: 'Workflow', companyName: 'ACME\tCORP' }).ok
    ).toBe(false);
  });

  test('rejects Workflow payloads exceeding Version 3 L capacity', () => {
    const tooLongAlpha = generateAssetQr({
      assetCode: 'V26-1C101-0014',
      dataSource: 'Workflow',
      companyName: 'A'.repeat(64), // 64 + 14 = 78 > 77 alphanumeric
    });
    expect(tooLongAlpha.ok).toBe(false);
    expect(tooLongAlpha.error).toContain('超出 QR Code 容量限制');

    const tooLongByte = generateAssetQr({
      assetCode: 'V26-1C101-0014',
      dataSource: 'Workflow',
      companyName: 'a'.repeat(40), // 40 + 14 = 54 > 53 bytes
    });
    expect(tooLongByte.ok).toBe(false);
    expect(tooLongByte.error).toContain('超出 QR Code 容量限制');
  });

  test('rejects unsupported data sources', () => {
    const res = generateAssetQr({
      assetCode: 'V26-1C101-0014',
      dataSource: 'UnknownSource',
    });
    expect(res.ok).toBe(false);
    expect(res.error).toContain('不支援的資料來源');
  });
});
