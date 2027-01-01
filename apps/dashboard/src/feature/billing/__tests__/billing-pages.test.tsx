import { describe, it, expect, vi, beforeEach } from 'vitest'
import type * as ReactRouterModule from '@tanstack/react-router'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BillingOverviewPage } from '../components/BillingOverviewPage'
import { BillingInvoicesPage } from '../components/BillingInvoicesPage'
import { BillingGatewaysPage } from '../components/BillingGatewaysPage'
import { BillingPaymentsPage } from '../components/BillingPaymentsPage'
import { BillingDisputesPage } from '../components/BillingDisputesPage'
import { billingApi } from '../api/billing-api'
import { persistAndVerifyRecoveryRecord, validateRecoveryRecord } from '../utils/refund-recovery'

const routerState = {
  search: {} as Record<string, unknown>,
  navigate: vi.fn(),
}

vi.mock('@tanstack/react-router', async (importOriginal) => {
  const actual = await importOriginal<typeof ReactRouterModule>()
  return {
    ...actual,
    useSearch: () => routerState.search,
    useNavigate: () => routerState.navigate,
  }
})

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
    getRefunds: vi.fn(),
    getPaymentUnresolvedRefunds: vi.fn(),
    confirmRefund: vi.fn(),
    openDispute: vi.fn(),
    getDisputes: vi.fn(),
    resolveDispute: vi.fn(),
    getDisputeAccountingContext: vi.fn(),
    correctDisputeAccounting: vi.fn(),
    restoreDisputeEntitlement: vi.fn(),
    toggleGateway: vi.fn(),
    setDefaultGateway: vi.fn(),
    testGatewayConnection: vi.fn(),
  },
}))

async function openRefundAction(index = 0) {
  const actionButtons = await screen.findAllByRole('button', { name: 'invoices.actions' })
  fireEvent.click(actionButtons[index])
  fireEvent.click(await screen.findByText('payments.refund'))
}

function renderWithQuery(ui: React.ReactElement) {
  const qc = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  return render(<QueryClientProvider client={qc}>{ui}</QueryClientProvider>)
}

describe('Billing Platform Admin UI', () => {
  beforeEach(() => {
    vi.restoreAllMocks()
    vi.clearAllMocks()
    vi.mocked(billingApi.getRefunds).mockResolvedValue({
      items: [],
      totalCount: 0,
      pageNumber: 1,
      pageSize: 20,
    })
    vi.mocked(billingApi.getPaymentUnresolvedRefunds).mockImplementation(async (paymentId) => ({
      paymentId,
      tenantId: 'ten-1',
      environment: 'Test',
      hasUnresolvedRefunds: false,
      unresolvedCount: 0,
      unresolvedRefunds: [],
      checkedIdempotencyKey: null,
      checkedIdempotencyKeyStatus: null,
      checkedIdempotencyKeyRefundId: null,
    }))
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
    expect(screen.getByText('overview.methods.paymob (3)')).toBeTruthy()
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
    fireEvent.click(screen.getByRole('button', { name: 'invoices.actions' }))
    expect(await screen.findByText('invoices.recordManualPayment')).toBeTruthy()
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

  it('T20: preserves logical idempotencyKey across failed retry, dialog reopen, and remount in BillingPaymentsPage', async () => {
    sessionStorage.clear()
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

    const firstRender = renderWithQuery(<BillingPaymentsPage />)

    await openRefundAction()
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())
    const inputs = screen.getAllByRole('textbox')
    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Customer requested cancellation' } })

    // #20: Rapid duplicate clicks only initiate one logical submission
    const submitBtn = screen.getByText('invoices.submit')
    fireEvent.click(submitBtn)
    fireEvent.click(submitBtn)

    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(1))
    // #12, #17: Transport failure without refundId preserves original operation even when backend returns empty unresolvedCount
    expect(await screen.findByText('payments.refundGuard.transportUncertain')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #13, #14: Editing amount or reason after transport failure cannot create a new key or enable Submit
    fireEvent.change(screen.getByRole('spinbutton'), { target: { value: '125' } })
    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Attempted overwrite reason' } })
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    expect(screen.getByText('payments.refundGuard.transportUncertain')).toBeTruthy()

    // #15: Simulate closing dialog & full page reload (remount) -> restores original uncertain operation
    firstRender.unmount()
    renderWithQuery(<BillingPaymentsPage />)

    await openRefundAction()
    expect(await screen.findByText('payments.refundGuard.transportUncertain')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #16: Recovery uses the original idempotency key and original payload (500, 'Customer requested cancellation')
    fireEvent.click(screen.getByText('payments.refundGuard.recoverOriginal'))
    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(2))

    const firstCallPayload = vi.mocked(billingApi.executeRefund).mock.calls[0][1]
    const secondCallPayload = vi.mocked(billingApi.executeRefund).mock.calls[1][1]
    expect(firstCallPayload.idempotencyKey).toBeTruthy()
    expect(secondCallPayload.idempotencyKey).toBe(firstCallPayload.idempotencyKey)
    expect(secondCallPayload.amount).toBe(500)
    expect(secondCallPayload.reason).toBe('Customer requested cancellation')
    expect(sessionStorage.length).toBe(0)
  })

  it('preserves idempotency key on HTTP 200 Unknown outcome across dialog reopen and reload, and clears only on terminal outcome', async () => {
    sessionStorage.clear()
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-r3-unk',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-TEST-2026-00001',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-REF-R3-UNK',
          externalPaymentId: 'EXT-R3-UNK',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    vi.mocked(billingApi.executeRefund)
      .mockResolvedValueOnce({
        id: 'ref-unk-1',
        tenantId: 'ten-1',
        tenantName: 'Al-Nour Clinic',
        paymentId: 'pay-r3-unk',
        invoiceId: 'inv-1',
        invoiceNumber: 'INV-TEST-2026-00001',
        gatewayKey: 'paymob',
        environment: 'Test',
        status: 'Unknown',
        currency: 'EGP',
        amount: 500,
        reason: 'Gateway timeout unknown',
        requestedAtUtc: '2026-12-17T10:01:00Z',
        confirmedAtUtc: null,
        creditNoteNumber: null,
      })

    const firstRender = renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())
    const inputs = screen.getAllByRole('textbox')
    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Gateway timeout unknown' } })
    fireEvent.click(screen.getByText('invoices.submit'))

    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(1))
    expect(await screen.findByText('payments.refundGuard.transportUncertain')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    expect(sessionStorage.length).toBe(1)

    // #13 & #14: Editing amount or reason MUST NOT hide the payment-level safeguard or enable Submit
    fireEvent.change(screen.getByRole('spinbutton'), { target: { value: '100' } })
    expect(screen.getByText('payments.refundGuard.transportUncertain')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Attempt bypass reason' } })
    expect(screen.getByText('payments.refundGuard.transportUncertain')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #15: Simulate closing dialog & full page reload (remount) with authoritative backend returning the Unknown refund
    vi.mocked(billingApi.getPaymentUnresolvedRefunds).mockResolvedValue({
      paymentId: 'pay-r3-unk',
      tenantId: 'ten-1',
      environment: 'Test',
      hasUnresolvedRefunds: true,
      unresolvedCount: 1,
      unresolvedRefunds: [
        {
          id: 'ref-unk-1',
          paymentId: 'pay-r3-unk',
          invoiceId: 'inv-1',
          status: 'Unknown',
          currency: 'EGP',
          amount: 500,
          reason: 'Gateway timeout unknown',
          externalRefundId: null,
          idempotencyKey: 'k-unk-1',
          requestedAtUtc: '2026-12-17T10:01:00Z',
        },
      ],
      checkedIdempotencyKey: 'k-unk-1',
      checkedIdempotencyKeyStatus: 'Unknown',
      checkedIdempotencyKeyRefundId: 'ref-unk-1',
    })

    firstRender.unmount()
    renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()

    expect(await screen.findByText('payments.refundGuard.unresolvedBanner:1')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #17 (Verify): Verify button invokes authoritative confirmRefund(refundId), NOT executeRefund replay
    vi.mocked(billingApi.confirmRefund).mockResolvedValueOnce({
      id: 'ref-unk-1',
      tenantId: 'ten-1',
      tenantName: 'Al-Nour Clinic',
      paymentId: 'pay-r3-unk',
      invoiceId: 'inv-1',
      invoiceNumber: 'INV-TEST-2026-00001',
      gatewayKey: 'paymob',
      environment: 'Test',
      status: 'Confirmed',
      currency: 'EGP',
      amount: 500,
      reason: 'Gateway timeout unknown',
      requestedAtUtc: '2026-12-17T10:01:00Z',
      confirmedAtUtc: '2026-12-17T10:02:00Z',
      creditNoteNumber: 'CN-TEST-2026-00099',
    })
    vi.mocked(billingApi.getPaymentUnresolvedRefunds).mockResolvedValue({
      paymentId: 'pay-r3-unk',
      tenantId: 'ten-1',
      environment: 'Test',
      hasUnresolvedRefunds: false,
      unresolvedCount: 0,
      unresolvedRefunds: [],
      checkedIdempotencyKey: 'k-unk-1',
      checkedIdempotencyKeyStatus: 'Confirmed',
      checkedIdempotencyKeyRefundId: 'ref-unk-1',
    })

    fireEvent.click(screen.getByText('payments.verify'))
    await waitFor(() => expect(billingApi.confirmRefund).toHaveBeenCalledWith('ref-unk-1', undefined))
    expect(billingApi.executeRefund).toHaveBeenCalledTimes(1)
    await waitFor(() => expect(sessionStorage.length).toBe(0))
  })

  it('enforces fail-closed query lifecycle across loading, error, failed refresh, payment switch, and direct submit (#5-#8, #19)', async () => {
    sessionStorage.clear()
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-clean',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-TEST-2026-00001',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-CLEAN',
          externalPaymentId: 'EXT-CLEAN',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
        {
          id: 'pay-dirty',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-2',
          invoiceNumber: 'INV-TEST-2026-00002',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-DIRTY',
          externalPaymentId: 'EXT-DIRTY',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 2,
      pageNumber: 1,
      pageSize: 15,
    })

    // #5: Initial loading blocks submission + #19 direct form submit cannot bypass
    let resolveLoad!: (val: Awaited<ReturnType<typeof billingApi.getPaymentUnresolvedRefunds>>) => void
    vi.mocked(billingApi.getPaymentUnresolvedRefunds).mockImplementationOnce(
      () => new Promise((res) => { resolveLoad = res }),
    )

    renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction(0)

    expect(await screen.findByText('payments.refundGuard.loading')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    const form = screen.getByText('invoices.submit').closest('form')!
    fireEvent.submit(form)
    expect(billingApi.executeRefund).not.toHaveBeenCalled()

    // Settle initial load as clean empty, then #7 failed refresh with previously cached empty data blocks submission
    resolveLoad({
      paymentId: 'pay-clean',
      tenantId: 'ten-1',
      environment: 'Test',
      hasUnresolvedRefunds: false,
      unresolvedCount: 0,
      unresolvedRefunds: [],
      checkedIdempotencyKey: null,
      checkedIdempotencyKeyStatus: null,
      checkedIdempotencyKeyRefundId: null,
    })
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())

    // #8: Switching to pay-dirty whose query fails (#6) blocks submission and shows error
    vi.mocked(billingApi.getPaymentUnresolvedRefunds).mockRejectedValueOnce(new Error('503 Unavailable'))
    fireEvent.click(screen.getByText('invoices.cancel'))
    await openRefundAction(1)

    expect(await screen.findByText('payments.refundGuard.error')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    fireEvent.submit(screen.getByText('invoices.submit').closest('form')!)
    expect(billingApi.executeRefund).not.toHaveBeenCalled()
  })

  it('blocks on older and multiple unresolved refunds until all are authoritatively resolved (#9, #10, #11, #18)', async () => {
    sessionStorage.clear()
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-multi',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-TEST-2026-00001',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-MULTI',
          externalPaymentId: 'EXT-MULTI',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    // #9, #10: Older + multiple unresolved refunds returned by dedicated endpoint
    vi.mocked(billingApi.getPaymentUnresolvedRefunds)
      .mockResolvedValueOnce({
        paymentId: 'pay-multi',
        tenantId: 'ten-1',
        environment: 'Test',
        hasUnresolvedRefunds: true,
        unresolvedCount: 2,
        unresolvedRefunds: [
          {
            id: 'ref-old-1',
            paymentId: 'pay-multi',
            invoiceId: 'inv-1',
            status: 'Pending',
            currency: 'EGP',
            amount: 50,
            reason: 'Older pending',
            externalRefundId: 'EXT-1',
            idempotencyKey: 'k-1',
            requestedAtUtc: '2026-12-01T10:00:00Z',
          },
          {
            id: 'ref-unk-2',
            paymentId: 'pay-multi',
            invoiceId: 'inv-1',
            status: 'Unknown',
            currency: 'EGP',
            amount: 75,
            reason: 'Second unknown',
            externalRefundId: null,
            idempotencyKey: 'k-2',
            requestedAtUtc: '2026-12-17T10:00:00Z',
          },
        ],
        checkedIdempotencyKey: null,
        checkedIdempotencyKeyStatus: null,
        checkedIdempotencyKeyRefundId: null,
      })
      // #11: Resolving 1 of 2 leaves 1 unresolved -> Submit MUST stay blocked
      .mockResolvedValueOnce({
        paymentId: 'pay-multi',
        tenantId: 'ten-1',
        environment: 'Test',
        hasUnresolvedRefunds: true,
        unresolvedCount: 1,
        unresolvedRefunds: [
          {
            id: 'ref-unk-2',
            paymentId: 'pay-multi',
            invoiceId: 'inv-1',
            status: 'Unknown',
            currency: 'EGP',
            amount: 75,
            reason: 'Second unknown',
            externalRefundId: null,
            idempotencyKey: 'k-2',
            requestedAtUtc: '2026-12-17T10:00:00Z',
          },
        ],
        checkedIdempotencyKey: null,
        checkedIdempotencyKeyStatus: null,
        checkedIdempotencyKeyRefundId: null,
      })
      // #18: Resolving the second -> unresolvedCount: 0 -> permits legitimate new refund
      .mockResolvedValue({
        paymentId: 'pay-multi',
        tenantId: 'ten-1',
        environment: 'Test',
        hasUnresolvedRefunds: false,
        unresolvedCount: 0,
        unresolvedRefunds: [],
        checkedIdempotencyKey: null,
        checkedIdempotencyKeyStatus: null,
        checkedIdempotencyKeyRefundId: null,
      })

    vi.mocked(billingApi.confirmRefund).mockResolvedValue({
      id: 'ref-old-1',
      tenantId: 'ten-1',
      tenantName: 'Al-Nour Clinic',
      paymentId: 'pay-multi',
      invoiceId: 'inv-1',
      invoiceNumber: 'INV-TEST-2026-00001',
      gatewayKey: 'paymob',
      environment: 'Test',
      status: 'Confirmed',
      currency: 'EGP',
      amount: 50,
      reason: 'Resolved',
      requestedAtUtc: '2026-12-01T10:00:00Z',
      confirmedAtUtc: '2026-12-17T10:05:00Z',
      creditNoteNumber: 'CN-1',
    })

    vi.mocked(billingApi.executeRefund).mockResolvedValueOnce({
      id: 'ref-new-3',
      tenantId: 'ten-1',
      tenantName: 'Al-Nour Clinic',
      paymentId: 'pay-multi',
      invoiceId: 'inv-1',
      invoiceNumber: 'INV-TEST-2026-00001',
      gatewayKey: 'paymob',
      environment: 'Test',
      status: 'Confirmed',
      currency: 'EGP',
      amount: 500,
      reason: 'Legitimate new refund',
      requestedAtUtc: '2026-12-17T10:10:00Z',
      confirmedAtUtc: '2026-12-17T10:10:00Z',
      creditNoteNumber: 'CN-3',
    })

    renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()
    expect(await screen.findByText('payments.refundGuard.unresolvedBanner:2')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #11: Resolve 1st of 2 -> banner updates to 1, Submit STILL disabled
    const verifyButtons = screen.getAllByText('payments.verify')
    fireEvent.click(verifyButtons[0])
    expect(await screen.findByText('payments.refundGuard.unresolvedBanner:1')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #18: Resolve 2nd -> Submit becomes enabled and new refund succeeds
    fireEvent.click(screen.getByText('payments.verify'))
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())

    const inputs = screen.getAllByRole('textbox')
    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Legitimate new refund' } })
    fireEvent.click(screen.getByText('invoices.submit'))
    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(1))
  })

  it('Round 6 (#5, #6, #13): blocks contradictory backend responses and same-payment refresh failures', async () => {
    sessionStorage.clear()
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-r6-inconsistent',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-TEST-2026-00001',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-R6-INC',
          externalPaymentId: 'EXT-R6-INC',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    // #5: unresolvedCount: 0 with non-empty unresolvedRefunds blocks submission
    vi.mocked(billingApi.getPaymentUnresolvedRefunds)
      .mockResolvedValueOnce({
        paymentId: 'pay-r6-inconsistent',
        tenantId: 'ten-1',
        environment: 'Test',
        hasUnresolvedRefunds: false,
        unresolvedCount: 0,
        unresolvedRefunds: [
          {
            id: 'ref-hidden-1',
            paymentId: 'pay-r6-inconsistent',
            invoiceId: 'inv-1',
            status: 'Pending',
            currency: 'EGP',
            amount: 50,
            reason: 'Contradictory item',
            externalRefundId: null,
            idempotencyKey: 'k-hid',
            requestedAtUtc: '2026-12-17T10:00:00Z',
          },
        ],
        checkedIdempotencyKey: null,
        checkedIdempotencyKeyStatus: null,
        checkedIdempotencyKeyRefundId: null,
      })
      // #6: Contradictory flags (hasUnresolvedRefunds: false, unresolvedCount: 1) blocks submission
      .mockResolvedValueOnce({
        paymentId: 'pay-r6-inconsistent',
        tenantId: 'ten-1',
        environment: 'Test',
        hasUnresolvedRefunds: false,
        unresolvedCount: 1,
        unresolvedRefunds: [],
        checkedIdempotencyKey: null,
        checkedIdempotencyKeyStatus: null,
        checkedIdempotencyKeyRefundId: null,
      })
      // #13: First clean empty, then same-payment refresh fails
      .mockResolvedValueOnce({
        paymentId: 'pay-r6-inconsistent',
        tenantId: 'ten-1',
        environment: 'Test',
        hasUnresolvedRefunds: false,
        unresolvedCount: 0,
        unresolvedRefunds: [],
        checkedIdempotencyKey: null,
        checkedIdempotencyKeyStatus: null,
        checkedIdempotencyKeyRefundId: null,
      })
      .mockRejectedValueOnce(new Error('Refresh failed'))

    renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()

    // #5 assertion
    expect(await screen.findByText('payments.refundGuard.error')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    fireEvent.submit(screen.getByText('invoices.submit').closest('form')!)
    expect(billingApi.executeRefund).not.toHaveBeenCalled()

    // #6 assertion via Refresh
    fireEvent.click(screen.getByText('payments.refundGuard.refresh'))
    await waitFor(() => expect(billingApi.getPaymentUnresolvedRefunds).toHaveBeenCalledTimes(2))
    expect(screen.getByText('payments.refundGuard.error')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #13: Same QueryClient & same payment identity — clean empty cached, then close & reopen triggers failed refresh
    fireEvent.click(screen.getByText('payments.refundGuard.refresh'))
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())
    fireEvent.click(screen.getByText('invoices.cancel'))
    await openRefundAction()
    expect(await screen.findByText('payments.refundGuard.error')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    expect(billingApi.executeRefund).not.toHaveBeenCalled()
  })

  it('Round 6 (#7-#12, #14): fails closed on QuotaExceededError, SecurityError, and corrupted storage, releases lock, and permits retry once storage recovers', async () => {
    sessionStorage.clear()
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-r6-storage',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-TEST-2026-00001',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-R6-STOR',
          externalPaymentId: 'EXT-R6-STOR',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    vi.mocked(billingApi.executeRefund).mockResolvedValueOnce({
      id: 'ref-r6-ok',
      tenantId: 'ten-1',
      tenantName: 'Al-Nour Clinic',
      paymentId: 'pay-r6-storage',
      invoiceId: 'inv-1',
      invoiceNumber: 'INV-TEST-2026-00001',
      gatewayKey: 'paymob',
      environment: 'Test',
      status: 'Confirmed',
      currency: 'EGP',
      amount: 500,
      reason: 'Storage recovered refund',
      requestedAtUtc: '2026-12-17T10:00:00Z',
      confirmedAtUtc: '2026-12-17T10:00:00Z',
      creditNoteNumber: 'CN-R6-1',
    })

    // #9: Corrupted recovery storage fails closed and blocks submission
    sessionStorage.setItem('taboor:billing:refund-recovery:pay-r6-storage', '{corrupted-json')
    const view = renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()
    expect(await screen.findByText('payments.refundGuard.storageError')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    expect(billingApi.executeRefund).not.toHaveBeenCalled()

    // Clear corrupted storage and retry check -> Submit becomes enabled
    sessionStorage.clear()
    fireEvent.click(screen.getByText('payments.refundGuard.retryStorage'))
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())

    // #7 & #10: QuotaExceededError prevents ExecuteRefund and releases lock
    const setItemSpy = vi.spyOn(Object.getPrototypeOf(sessionStorage) as Storage, 'setItem')
    setItemSpy.mockImplementationOnce(() => {
      throw new DOMException('Quota exceeded', 'QuotaExceededError')
    })

    const inputs = screen.getAllByRole('textbox')
    fireEvent.change(inputs[inputs.length - 1], { target: { value: 'Storage recovered refund' } })
    fireEvent.click(screen.getByText('invoices.submit'))

    expect(await screen.findByText('payments.refundGuard.storageError')).toBeTruthy()
    expect(billingApi.executeRefund).not.toHaveBeenCalled()
    expect(screen.getByText('invoices.submit')).toBeDisabled()

    // #8: SecurityError also prevents ExecuteRefund
    fireEvent.click(screen.getByText('payments.refundGuard.retryStorage'))
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())
    setItemSpy.mockImplementationOnce(() => {
      throw new DOMException('Security error', 'SecurityError')
    })
    fireEvent.click(screen.getByText('invoices.submit'))
    expect(await screen.findByText('payments.refundGuard.storageError')).toBeTruthy()
    expect(billingApi.executeRefund).not.toHaveBeenCalled()

    // #14: Restore storage + retry check -> legitimate submission succeeds (lock was released)
    setItemSpy.mockRestore()
    fireEvent.click(screen.getByText('payments.refundGuard.retryStorage'))
    await waitFor(() => expect(screen.getByText('invoices.submit')).not.toBeDisabled())
    fireEvent.click(screen.getByText('invoices.submit'))
    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(1))

    // #11 & #12: Existing unresolved recovery identity survives storage errors and cannot dispatch with replacement key
    view.unmount()
    sessionStorage.setItem(
      'taboor:billing:refund-recovery:pay-r6-storage',
      JSON.stringify({
        paymentId: 'pay-r6-storage',
        idempotencyKey: 'orig-r6-key',
        amount: '500.00',
        reason: 'Original reason',
        invoiceId: 'inv-1',
        localState: 'TransportUncertain',
      }),
    )
    renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()
    expect(await screen.findByText('payments.refundGuard.transportUncertain')).toBeTruthy()

    const failSetSpy = vi.spyOn(Object.getPrototypeOf(sessionStorage) as Storage, 'setItem').mockImplementation(() => {
      throw new DOMException('Quota exceeded', 'QuotaExceededError')
    })
    fireEvent.click(screen.getByText('payments.refundGuard.recoverOriginal'))
    expect(await screen.findByText('payments.refundGuard.storageError')).toBeTruthy()
    // Round 07: storage failure before dispatch MUST prevent ExecuteRefund while preserving containment & identity
    expect(billingApi.executeRefund).toHaveBeenCalledTimes(1)
    expect(screen.getByText('payments.refundGuard.transportUncertain')).toBeTruthy()
    failSetSpy.mockRestore()
  })

  it('Round 7 (#1-#6): validates every RefundRecoveryRecord field strictly and rejects missing/malformed values', () => {
    const base = {
      paymentId: 'pay-r7',
      idempotencyKey: 'idem-r7-1',
      invoiceId: 'inv-r7-1',
      amount: '150.00',
      reason: 'Valid refund reason',
      localState: 'TransportUncertain',
    }

    // #1: Valid JSON with missing invoiceId property
    const missingInv = { ...base }
    delete (missingInv as Record<string, unknown>).invoiceId
    expect(validateRecoveryRecord(missingInv, 'pay-r7').ok).toBe(false)

    // #2: Malformed invoiceId
    expect(validateRecoveryRecord({ ...base, invoiceId: '' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, invoiceId: '   ' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, invoiceId: 123 }, 'pay-r7').ok).toBe(false)

    // #3: Explicit null invoiceId is permitted by API contract
    const explicitNull = validateRecoveryRecord({ ...base, invoiceId: null }, 'pay-r7')
    expect(explicitNull.ok).toBe(true)
    if (explicitNull.ok) expect(explicitNull.value.invoiceId).toBeNull()

    // #4: Invalid amount strings (non-finite, zero, negative, unsupported precision)
    for (const badAmount of ['NaN', 'Infinity', '0.00', '-50.00', '10.123', '10', ' 10.00']) {
      expect(validateRecoveryRecord({ ...base, amount: badAmount }, 'pay-r7').ok).toBe(false)
    }

    // #5: Missing or malformed paymentId and idempotencyKey
    expect(validateRecoveryRecord({ ...base, paymentId: 'other-pay' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, paymentId: '' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, idempotencyKey: '' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, idempotencyKey: 'has space' }, 'pay-r7').ok).toBe(false)

    // #6: Invalid reason and localState
    expect(validateRecoveryRecord({ ...base, reason: 'abc' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, reason: '  padded  ' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, localState: 'Confirmed' }, 'pay-r7').ok).toBe(false)
    expect(validateRecoveryRecord({ ...base, localState: 'BadState' }, 'pay-r7').ok).toBe(false)
  })

  it('Round 7 (#7-#12): enforces full-payload readback equivalence, preserves multi-invoice selection, and blocks tampered/invalid recovery', async () => {
    sessionStorage.clear()
    vi.mocked(billingApi.getPayments).mockResolvedValue({
      items: [
        {
          id: 'pay-r7-ui',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          invoiceId: 'inv-default',
          invoiceNumber: 'INV-DEF',
          gatewayKey: 'paymob',
          manualPaymentMethod: null,
          workflowType: 'OnlinePaymentLink',
          environment: 'Test',
          status: 'Succeeded',
          currency: 'EGP',
          amount: 500,
          refundedAmount: 0,
          internalReference: 'PAY-R7-UI',
          externalPaymentId: 'EXT-R7-UI',
          paidAtUtc: '2026-12-17T10:00:00Z',
          createdAtUtc: '2026-12-17T10:00:00Z',
        },
      ],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 15,
    })

    // #7 & #8: Same idempotencyKey but different invoiceId, amount, or reason during readback MUST fail
    const originalRecord = {
      paymentId: 'pay-r7-ui',
      idempotencyKey: 'idem-r7-eq',
      invoiceId: 'inv-original',
      amount: '200.00',
      reason: 'Original multi-invoice refund',
      localState: 'TransportUncertain' as const,
    }
    expect(persistAndVerifyRecoveryRecord(originalRecord).ok).toBe(true)

    const proto = Object.getPrototypeOf(sessionStorage) as Storage
    const realGetItem = proto.getItem
    const getItemSpy = vi.spyOn(proto, 'getItem').mockImplementation(function (this: Storage, key: string) {
      const val = realGetItem.call(this, key)
      if (key === 'taboor:billing:refund-recovery:pay-r7-ui' && val) {
        const parsed = JSON.parse(val)
        return JSON.stringify({ ...parsed, invoiceId: 'inv-tampered' })
      }
      return val
    })
    expect(persistAndVerifyRecoveryRecord(originalRecord, { allowSameKeyUpdate: true }).ok).toBe(false)

    getItemSpy.mockImplementation(function (this: Storage, key: string) {
      const val = realGetItem.call(this, key)
      if (key === 'taboor:billing:refund-recovery:pay-r7-ui' && val) {
        const parsed = JSON.parse(val)
        return JSON.stringify({ ...parsed, amount: '999.00', reason: 'Tampered reason' })
      }
      return val
    })
    expect(persistAndVerifyRecoveryRecord(originalRecord, { allowSameKeyUpdate: true }).ok).toBe(false)
    getItemSpy.mockRestore()

    // #10 & #12: Invalid recovery record (missing invoiceId) in storage blocks UI and never dispatches ExecuteRefund
    sessionStorage.setItem(
      'taboor:billing:refund-recovery:pay-r7-ui',
      JSON.stringify({
        paymentId: 'pay-r7-ui',
        idempotencyKey: 'idem-bad',
        amount: '200.00',
        reason: 'Missing invoiceId field',
        localState: 'TransportUncertain',
      }),
    )
    const view = renderWithQuery(<BillingPaymentsPage />)
    await openRefundAction()
    expect(await screen.findByText('payments.refundGuard.storageError')).toBeTruthy()
    expect(screen.getByText('invoices.submit')).toBeDisabled()
    expect(billingApi.executeRefund).not.toHaveBeenCalled()

    // #9 & #11: Valid recovery record for multi-invoice payment preserves original invoiceId ('inv-original', not 'inv-default') and dispatches exact original payload
    sessionStorage.setItem('taboor:billing:refund-recovery:pay-r7-ui', JSON.stringify(originalRecord))
    fireEvent.click(screen.getByText('payments.refundGuard.retryStorage'))
    expect(await screen.findByText('payments.refundGuard.transportUncertain')).toBeTruthy()

    vi.mocked(billingApi.executeRefund).mockResolvedValueOnce({
      id: 'ref-r7-ok',
      tenantId: 'ten-1',
      tenantName: 'Al-Nour Clinic',
      paymentId: 'pay-r7-ui',
      invoiceId: 'inv-original',
      invoiceNumber: 'INV-ORIG',
      gatewayKey: 'paymob',
      environment: 'Test',
      status: 'Confirmed',
      currency: 'EGP',
      amount: 200,
      reason: 'Original multi-invoice refund',
      requestedAtUtc: '2026-12-17T10:00:00Z',
      confirmedAtUtc: '2026-12-17T10:00:00Z',
      creditNoteNumber: 'CN-R7-1',
    })

    fireEvent.click(screen.getByText('payments.refundGuard.recoverOriginal'))
    await waitFor(() => expect(billingApi.executeRefund).toHaveBeenCalledTimes(1))
    expect(vi.mocked(billingApi.executeRefund).mock.calls[0][1]).toEqual({
      amount: 200,
      reason: 'Original multi-invoice refund',
      invoiceId: 'inv-original',
      idempotencyKey: 'idem-r7-eq',
    })
    view.unmount()
  })

  it('requires evidence and validates overlap capacity in BillingDisputesPage resolve and correction workflows', async () => {
    vi.mocked(billingApi.getDisputes).mockResolvedValue({
      items: [
        {
          id: 'disp-open-1',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          paymentId: 'pay-1',
          environment: 'Test',
          providerKey: 'paymob',
          providerDisputeId: 'CB-OPEN-1',
          currency: 'EGP',
          disputedAmount: 60,
          chargebackFeeAmount: 5,
          status: 'Opened',
          reason: 'Cardholder dispute',
          adminNotes: null,
          openedAtUtc: '2026-12-18T10:00:00Z',
          resolvedAtUtc: null,
          concurrencyStamp: 'stamp-open-1',
          reversalAccountingMode: 'Unclassified',
        },
        {
          id: 'disp-lost-1',
          tenantId: 'ten-1',
          tenantName: 'Al-Nour Clinic',
          paymentId: 'pay-1',
          environment: 'Test',
          providerKey: 'paymob',
          providerDisputeId: 'CB-LOST-1',
          currency: 'EGP',
          disputedAmount: 60,
          chargebackFeeAmount: 5,
          status: 'Lost',
          reason: 'Ambiguous dispute',
          adminNotes: null,
          openedAtUtc: '2026-12-18T09:00:00Z',
          resolvedAtUtc: '2026-12-18T09:30:00Z',
          concurrencyStamp: 'stamp-lost-1',
          reversalAccountingMode: 'Unclassified',
        },
      ],
      totalCount: 2,
      pageNumber: 1,
      pageSize: 20,
    })

    vi.mocked(billingApi.getDisputeAccountingContext).mockImplementation(async (id: string) => ({
      dispute: {
        id,
        tenantId: 'ten-1',
        tenantName: 'Al-Nour Clinic',
        paymentId: 'pay-1',
        environment: 'Test',
        providerKey: 'paymob',
        providerDisputeId: id === 'disp-open-1' ? 'CB-OPEN-1' : 'CB-LOST-1',
        currency: 'EGP',
        disputedAmount: 60,
        chargebackFeeAmount: 5,
        status: id === 'disp-open-1' ? 'Opened' : 'Lost',
        reason: 'Dispute',
        adminNotes: null,
        openedAtUtc: '2026-12-18T10:00:00Z',
        resolvedAtUtc: null,
        concurrencyStamp: id === 'disp-open-1' ? 'stamp-open-1' : 'stamp-lost-1',
        reversalAccountingMode: 'Unclassified',
      },
      paymentAmount: 100,
      paymentStatus: 'PartiallyRefunded',
      paymentExternalReference: 'EXT-100',
      requiresEvidenceForClassification: true,
      hasAmbiguousReversal: true,
      relatedInvoices: [
        {
          invoiceId: 'inv-1',
          invoiceNumber: 'INV-100',
          purpose: 'InitialSubscription',
          total: 100,
          allocatedPaymentAmount: 100,
          creditFundingAmount: 0,
          subscriptionId: 'sub-1',
          subscriptionStatus: 'Canceled',
          fundedEntitlementId: 'ent-1',
          currentEntitlementId: 'ent-1',
          isEligibleForManualRestoration: true,
          restorationIneligibilityReason: null,
          subscriptionConcurrencyStamp: 'sub-stamp-1',
          subscriptionEndDateUtc: '2027-01-18T10:00:00Z',
        },
      ],
      confirmedRefunds: [
        {
          refundId: 'ref-40',
          invoiceId: 'inv-1',
          amount: 40,
          status: 'Confirmed',
          alreadyOverlappedAmount: 0,
          remainingOverlappableAmount: 40,
          confirmedAtUtc: '2026-12-18T08:00:00Z',
        },
      ],
      otherLostDisputes: [],
      openDiscrepancies: [
        {
          discrepancyId: 'disc-1',
          discrepancyType: 'StatusMismatch',
          summary: '[AmbiguousReversal:INV-100] Needs evidence',
          expectedAmount: 100,
          observedAmount: 60,
          createdAtUtc: '2026-12-18T09:30:00Z',
        },
      ],
      accountingHistory: [
        {
          historyId: 'hist-1',
          previousMode: 'Unclassified',
          newMode: 'Unclassified',
          previousOverlappingRefundId: null,
          newOverlappingRefundId: null,
          previousOverlappingDisputeId: null,
          newOverlappingDisputeId: null,
          previousOverlappingAmount: null,
          newOverlappingAmount: null,
          evidenceSource: 'BankChargebackNotice',
          evidenceReference: 'BCN-PREV-01',
          justification: 'Initial audit note',
          actorUserId: 'admin-1',
          recordedAtUtc: '2026-12-18T09:40:00Z',
          entitlementTerminatedAfterEvaluation: false,
          entitlementEvaluationOutcome: 'WithheldAmbiguousReversalOverlap',
        },
      ],
    }))

    vi.mocked(billingApi.resolveDispute).mockResolvedValue({} as never)
    vi.mocked(billingApi.correctDisputeAccounting).mockResolvedValue({} as never)
    vi.mocked(billingApi.restoreDisputeEntitlement).mockResolvedValue({} as never)

    const view = renderWithQuery(<BillingDisputesPage />)

    // 1. Resolve Lost workflow: Independent requires evidence, OverlapsExistingReversal validates max target amount (40)
    const actionBtns1 = await screen.findAllByRole('button', { name: 'invoices.actions' })
    fireEvent.click(actionBtns1[0])
    fireEvent.click(await screen.findByText('disputes.markLost'))
    expect(await screen.findByText('disputes.dialog.evidenceRequiredNotice')).toBeTruthy()

    fireEvent.change(screen.getByLabelText('disputes.dialog.modeLabel'), {
      target: { value: 'OverlapsExistingReversal' },
    })
    expect(screen.getByText('disputes.dialog.submitResolveLost')).toBeDisabled()

    fireEvent.change(screen.getByLabelText('disputes.dialog.evidenceSourceLabel'), {
      target: { value: 'ProviderSettlementReport' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.evidenceReferenceLabel'), {
      target: { value: 'STL-2026-0040' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.justificationLabel'), {
      target: { value: 'Settlement report confirms 40 EGP overlap.' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.overlapTargetLabel'), {
      target: { value: 'refund:ref-40' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.overlapAmountLabel'), {
      target: { value: '50' }, // exceeds 40 EGP refund cap!
    })
    expect(screen.getByText('disputes.dialog.validationError.amountInvalid')).toBeTruthy()
    expect(screen.getByText('disputes.dialog.submitResolveLost')).toBeDisabled()

    fireEvent.change(screen.getByLabelText('disputes.dialog.overlapAmountLabel'), {
      target: { value: '40' },
    })

    fireEvent.click(screen.getByText('disputes.dialog.submitResolveLost'))
    await waitFor(() => expect(billingApi.resolveDispute).toHaveBeenCalledTimes(1))
    expect(vi.mocked(billingApi.resolveDispute).mock.calls[0][1]).toEqual({
      won: false,
      adminNotes: undefined,
      reversalAccountingMode: 'OverlapsExistingReversal',
      overlappingRefundId: 'ref-40',
      overlappingDisputeId: null,
      overlappingAmount: 40,
      evidenceSource: 'ProviderSettlementReport',
      evidenceReference: 'STL-2026-0040',
      justification: 'Settlement report confirms 40 EGP overlap.',
    })

    // 2. Review / Correct Accounting workflow on finalized Lost dispute
    const actionBtns2 = await screen.findAllByRole('button', { name: 'invoices.actions' })
    fireEvent.click(actionBtns2[1])
    fireEvent.click(await screen.findByText('disputes.reviewAccounting'))
    expect(await screen.findByText('BCN-PREV-01')).toBeTruthy()
    expect(screen.getByText(/\[AmbiguousReversal:INV-100\]/)).toBeTruthy()

    fireEvent.change(screen.getByLabelText('disputes.dialog.modeLabel'), {
      target: { value: 'Independent' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.evidenceSourceLabel'), {
      target: { value: 'BankChargebackNotice' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.evidenceReferenceLabel'), {
      target: { value: 'BCN-CORR-0060' },
    })
    fireEvent.change(screen.getByLabelText('disputes.dialog.justificationLabel'), {
      target: { value: 'Bank notice confirms 60 EGP is independent.' },
    })

    fireEvent.click(screen.getByText('disputes.dialog.submitCorrection'))
    await waitFor(() => expect(billingApi.correctDisputeAccounting).toHaveBeenCalledTimes(1))
    expect(vi.mocked(billingApi.correctDisputeAccounting).mock.calls[0]).toEqual([
      'disp-lost-1',
      {
        expectedConcurrencyStamp: 'stamp-lost-1',
        reversalAccountingMode: 'Independent',
        evidenceSource: 'BankChargebackNotice',
        evidenceReference: 'BCN-CORR-0060',
        justification: 'Bank notice confirms 60 EGP is independent.',
        overlappingRefundId: null,
        overlappingDisputeId: null,
        overlappingAmount: null,
      },
    ])

    // 3. Manual Entitlement Restoration workflow requires reason + explicit confirmation checkbox
    const actionBtns3 = await screen.findAllByRole('button', { name: 'invoices.actions' })
    fireEvent.click(actionBtns3[1])
    fireEvent.click(await screen.findByText('disputes.reviewAccounting'))
    expect(await screen.findByText('disputes.dialog.restoration.title')).toBeTruthy()
    expect(screen.getByText('disputes.dialog.restoration.submit')).toBeDisabled()

    fireEvent.change(screen.getByLabelText('disputes.dialog.restoration.reasonLabel'), {
      target: { value: 'Verified overlap leaves remaining net funding.' },
    })
    expect(screen.getByText('disputes.dialog.restoration.submit')).toBeDisabled()

    fireEvent.click(screen.getByLabelText('disputes.dialog.restoration.confirmLabel'))
    expect(screen.getByText('disputes.dialog.restoration.submit')).not.toBeDisabled()

    fireEvent.click(screen.getByText('disputes.dialog.restoration.submit'))
    await waitFor(() => expect(billingApi.restoreDisputeEntitlement).toHaveBeenCalledTimes(1))
    expect(vi.mocked(billingApi.restoreDisputeEntitlement).mock.calls[0]).toEqual([
      'disp-lost-1',
      {
        subscriptionId: 'sub-1',
        invoiceId: 'inv-1',
        expectedSubscriptionConcurrencyStamp: 'sub-stamp-1',
        reason: 'Verified overlap leaves remaining net funding.',
        confirmRestoration: true,
      },
    ])

    view.unmount()
  })
})
