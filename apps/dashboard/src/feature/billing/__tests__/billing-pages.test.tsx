import { describe, it, expect, vi, beforeEach } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BillingOverviewPage } from '../components/BillingOverviewPage'
import { BillingInvoicesPage } from '../components/BillingInvoicesPage'
import { BillingGatewaysPage } from '../components/BillingGatewaysPage'
import { BillingPaymentsPage } from '../components/BillingPaymentsPage'
import { billingApi } from '../api/billing-api'

vi.mock('react-i18next', () => ({
  useTranslation: () => ({
    t: (key: string, opts?: Record<string, unknown>) =>
      opts && 'count' in opts ? `${key}:${opts.count}` : key,
    i18n: { language: 'en' },
  }),
}))

vi.mock('#/feature/exports/components/ExportDialog', () => ({
  ExportDialog: () => null,
}))

vi.mock('../api/billing-api', () => ({
  billingApi: {
    getOverview: vi.fn(),
    getInvoices: vi.fn(),
    getPayments: vi.fn(),
    getGateways: vi.fn(),
    downloadInvoicePdf: vi.fn(),
    recordManualPayment: vi.fn(),
    createPaymentLink: vi.fn(),
    markComplimentary: vi.fn(),
    verifyPayment: vi.fn(),
    executeRefund: vi.fn(),
    openDispute: vi.fn(),
    toggleGateway: vi.fn(),
    setDefaultGateway: vi.fn(),
    testGatewayConnection: vi.fn(),
  },
}))

function renderWithQuery(ui: React.ReactElement) {
  const qc = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  return render(<QueryClientProvider client={qc}>{ui}</QueryClientProvider>)
}

describe('Billing Platform Admin UI', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('renders BillingOverviewPage KPIs and method distribution', async () => {
    vi.mocked(billingApi.getOverview).mockResolvedValue({
      environment: 'Test',
      currency: 'EGP',
      grossCollections: 1500,
      refundsTotal: 200,
      netCollections: 1300,
      outstandingReceivables: 500,
      overdueInvoicesCount: 1,
      failedPaymentsCount: 1,
      succeededPaymentsCount: 3,
      paymentSuccessRatePercent: 75,
      upcomingRenewalsCount: 2,
      openDisputesCount: 1,
      openReconciliationDiscrepanciesCount: 0,
      methodBreakdown: [{ methodKey: 'paymob', count: 3, amount: 1500 }],
    })

    renderWithQuery(<BillingOverviewPage />)
    expect(await screen.findByText('1,500.00 EGP')).toBeTruthy()
    expect(screen.getByText('1,300.00 EGP')).toBeTruthy()
    expect(screen.getByText('75.0%')).toBeTruthy()
    expect(screen.getByText('paymob (3)')).toBeTruthy()
  })

  it('renders BillingInvoicesPage rows and action buttons', async () => {
    vi.mocked(billingApi.getInvoices).mockResolvedValue({
      items: [
        {
          id: 'inv-1',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceNumber: 'INV-TEST-2026-00001',
          status: 'Unpaid',
          environment: 'Test',
          workflowType: 'Manual',
          purpose: 'ManualBilling',
          currency: 'EGP',
          total: 500,
          amountPaid: 0,
          outstandingBalance: 500,
          issuedAtUtc: '2026-12-17T10:00:00Z',
          dueAtUtc: '2026-12-24T10:00:00Z',
          paidAtUtc: null,
          createdAtUtc: '2026-12-17T10:00:00Z',
          concurrencyStamp: 'stamp-1',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    renderWithQuery(<BillingInvoicesPage />)
    expect(await screen.findByText('INV-TEST-2026-00001')).toBeTruthy()
    expect(screen.getByText('Al-Nour Clinic')).toBeTruthy()
    expect(screen.getByText('invoices.recordManualPayment')).toBeTruthy()
  })

  it('renders BillingGatewaysPage cards', async () => {
    vi.mocked(billingApi.getGateways).mockResolvedValue([
      {
        id: 'gw-1',
        key: 'paymob',
        displayNameEn: 'Paymob (Test Mode)',
        displayNameAr: 'باي موب',
        environment: 'Test',
        isEnabled: false,
        isDefault: false,
        supportsCheckout: true,
        supportsPaymentLinks: true,
        supportsWebhooks: true,
        supportsTokenization: false,
        supportsSavedCardCharge: false,
        supportsRefunds: false,
        supportsReconciliation: true,
        merchantId: '1255704',
        integrationId: '6052506',
        iframeId: '1096362',
        hasApiKey: false,
        hasSecretKey: false,
        hasHmacSecret: false,
        concurrencyStamp: 's1',
      },
    ])

    renderWithQuery(<BillingGatewaysPage />)
    expect(await screen.findByText('Paymob (Test Mode)')).toBeTruthy()
    expect(screen.getByText('gateways.testConnection')).toBeTruthy()
  })

  it('T20: preserves logical idempotencyKey across failed refund retry in BillingPaymentsPage', async () => {
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-t20-1',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-TEST-2026-00001',
          gatewayKey: 'paymob',
          environment: 'Test',
          workflowType: 'OnlinePaymentLink',
          manualPaymentMethod: null,
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-REF-T20',
          externalPaymentId: 'EXT-T20',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    vi.mocked(billingApi.executeRefund)
      .mockRejectedValueOnce(new Error('Network timeout'))
      .mockResolvedValueOnce({
        id: 'ref-1',
        tenantId: 'ten-1',
        tenantName: 'Al-Nour Clinic',
        paymentId: 'pay-t20-1',
        invoiceId: 'inv-1',
        invoiceNumber: 'INV-TEST-2026-00001',
        gatewayKey: 'paymob',
        environment: 'Test',
        status: 'Confirmed',
        currency: 'EGP',
        amount: 500,
        reason: 'Customer requested cancellation',
        requestedAtUtc: '2026-12-17T10:01:00Z',
        confirmedAtUtc: '2026-12-17T10:01:00Z',
        creditNoteNumber: 'CN-TEST-2026-00001',
      })

    renderWithQuery(<BillingPaymentsPage />)

    const refundBtn = await screen.findByText('payments.refund')
    fireEvent.click(refundBtn)

    const inputs = screen.getAllByRole('textbox')
    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Customer requested cancellation' } })

    const submitBtn = screen.getByText('invoices.submit')
    fireEvent.click(submitBtn)

    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(1))

    // Retry same logical refund after transient failure
    fireEvent.click(submitBtn)

    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(2))

    const firstCallPayload = vi.mocked(billingApi.executeRefund).mock.calls[0][1]
    const secondCallPayload = vi.mocked(billingApi.executeRefund).mock.calls[1][1]
    expect(firstCallPayload.idempotencyKey).toBeTruthy()
    expect(secondCallPayload.idempotencyKey).toBe(firstCallPayload.idempotencyKey)
  })
})
