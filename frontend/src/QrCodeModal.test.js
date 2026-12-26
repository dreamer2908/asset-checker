import React from 'react';
import '@testing-library/jest-dom';
import { render, screen, fireEvent } from '@testing-library/react';
import QrCodeModal from './QrCodeModal';
import { DEFAULT_COMPANY_NAME } from './utils/assetQr';

describe('QrCodeModal', () => {
  test('renders valid T100 QR code with caption and Version 2 EC Level H metadata', () => {
    const onClose = jest.fn();
    render(
      <QrCodeModal
        asset={{ 資產編號: 'V26-1C101-0014', 資產名稱: 'Test Laptop' }}
        dataSource="T100"
        companyName={DEFAULT_COMPANY_NAME}
        onClose={onClose}
      />
    );

    expect(screen.getByRole('img', { name: 'QR Code: V26-1C101-0014' })).toBeInTheDocument();
    expect(screen.getByTestId('qr-caption')).toHaveTextContent('V26-1C101-0014');
    expect(screen.getByText(/Version 2 \/ EC Level H/)).toBeInTheDocument();
  });

  test('renders valid Workflow QR code with company name caption and Version 3 EC Level L metadata', () => {
    const expectedText = `${DEFAULT_COMPANY_NAME}V26-1C101-0014`;
    const onClose = jest.fn();
    render(
      <QrCodeModal
        asset={{ 資產編號: 'V26-1C101-0014', 資產名稱: 'Test Machine' }}
        dataSource="Workflow"
        companyName={DEFAULT_COMPANY_NAME}
        onClose={onClose}
      />
    );

    expect(screen.getByRole('img', { name: `QR Code: ${expectedText}` })).toBeInTheDocument();
    expect(screen.getByTestId('qr-caption')).toHaveTextContent(expectedText);
    expect(screen.getByText(/Version 3 \/ EC Level L/)).toBeInTheDocument();
  });

  test('shows error alert and omits QR SVG for invalid or oversized content', () => {
    const onClose = jest.fn();
    render(
      <QrCodeModal
        asset={{ 資產編號: 'ABCDEFGHIJKLMNOPQRSTU', 資產名稱: 'Oversized Asset' }}
        dataSource="T100"
        companyName={DEFAULT_COMPANY_NAME}
        onClose={onClose}
      />
    );

    expect(screen.getByRole('alert')).toHaveTextContent('超出 QR Code 容量限制');
    expect(screen.queryByRole('img')).not.toBeInTheDocument();
  });

  test('calls onClose when clicking close button', () => {
    const onClose = jest.fn();
    render(
      <QrCodeModal
        asset={{ 資產編號: 'V26-1C101-0014', 資產名稱: 'Test Asset' }}
        dataSource="T100"
        companyName={DEFAULT_COMPANY_NAME}
        onClose={onClose}
      />
    );

    const closeButtons = screen.getAllByRole('button', { name: '關閉' });
    fireEvent.click(closeButtons[closeButtons.length - 1]);
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
