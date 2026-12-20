export type RefundRecoveryLocalState =
  | 'Submitting'
  | 'TransportUncertain'
  | 'Requested'
  | 'Pending'
  | 'Unknown'

export interface RefundRecoveryRecord {
  paymentId: string
  idempotencyKey: string
  invoiceId: string | null
  amount: string
  reason: string
  localState: RefundRecoveryLocalState
  refundId?: string
}

export type RecoveryStorageResult<T> =
  | { ok: true; value: T }
  | { ok: false; error: string }

const ALLOWED_LOCAL_STATES = new Set<RefundRecoveryLocalState>([
  'Submitting',
  'TransportUncertain',
  'Requested',
  'Pending',
  'Unknown',
])

const isNonEmptyIdentifier = (value: unknown, maxLength = 128): value is string =>
  typeof value === 'string'
  && value.length > 0
  && value.length <= maxLength
  && !/\s/.test(value)

export const getRecoveryStorageKey = (paymentId: string): string =>
  `taboor:billing:refund-recovery:${paymentId}`

export function normalizeRefundAmount(rawAmount: string): string | null {
  if (typeof rawAmount !== 'string') return null
  if (!/^\d+(\.\d{1,2})?$/.test(rawAmount)) return null
  const numeric = Number(rawAmount)
  if (!Number.isFinite(numeric) || numeric <= 0) return null
  return numeric.toFixed(2)
}

export function validateRecoveryRecord(
  raw: unknown,
  expectedPaymentId: string,
): RecoveryStorageResult<RefundRecoveryRecord> {
  if (!isNonEmptyIdentifier(expectedPaymentId)) {
    return { ok: false, error: 'Invalid expected payment identifier.' }
  }

  if (typeof raw !== 'object' || raw === null || Array.isArray(raw)) {
    return { ok: false, error: 'Recovery record must be a JSON object.' }
  }

  const obj = raw as Record<string, unknown>

  if (!isNonEmptyIdentifier(obj.paymentId) || obj.paymentId !== expectedPaymentId) {
    return { ok: false, error: 'Recovery record paymentId is missing or mismatched.' }
  }

  if (!isNonEmptyIdentifier(obj.idempotencyKey)) {
    return { ok: false, error: 'Recovery record idempotencyKey is missing or invalid.' }
  }

  if (!Object.prototype.hasOwnProperty.call(obj, 'invoiceId')) {
    return { ok: false, error: 'Recovery record invoiceId property is missing.' }
  }
  const rawInvoiceId = obj.invoiceId
  if (rawInvoiceId !== null && !isNonEmptyIdentifier(rawInvoiceId)) {
    return { ok: false, error: 'Recovery record invoiceId is malformed.' }
  }

  if (typeof obj.amount !== 'string' || !/^\d+\.\d{2}$/.test(obj.amount)) {
    return { ok: false, error: 'Recovery record amount is missing or has invalid precision.' }
  }
  const numericAmount = Number(obj.amount)
  if (!Number.isFinite(numericAmount) || numericAmount <= 0) {
    return { ok: false, error: 'Recovery record amount must be finite and positive.' }
  }

  if (
    typeof obj.reason !== 'string'
    || obj.reason.trim() !== obj.reason
    || obj.reason.length < 5
    || obj.reason.length > 500
  ) {
    return { ok: false, error: 'Recovery record reason violates request length constraints.' }
  }

  if (
    typeof obj.localState !== 'string'
    || !ALLOWED_LOCAL_STATES.has(obj.localState as RefundRecoveryLocalState)
  ) {
    return { ok: false, error: 'Recovery record localState is invalid.' }
  }

  let validatedRefundId: string | undefined
  if (Object.prototype.hasOwnProperty.call(obj, 'refundId') && obj.refundId !== undefined) {
    if (!isNonEmptyIdentifier(obj.refundId)) {
      return { ok: false, error: 'Recovery record refundId is malformed.' }
    }
    validatedRefundId = obj.refundId
  }

  return {
    ok: true,
    value: {
      paymentId: obj.paymentId,
      idempotencyKey: obj.idempotencyKey,
      invoiceId: rawInvoiceId,
      amount: obj.amount,
      reason: obj.reason,
      localState: obj.localState as RefundRecoveryLocalState,
      ...(validatedRefundId !== undefined ? { refundId: validatedRefundId } : {}),
    },
  }
}

export function areRecoveryRecordsEquivalent(
  a: RefundRecoveryRecord,
  b: RefundRecoveryRecord,
): boolean {
  return (
    a.paymentId === b.paymentId
    && a.idempotencyKey === b.idempotencyKey
    && a.invoiceId === b.invoiceId
    && a.amount === b.amount
    && a.reason === b.reason
    && a.localState === b.localState
    && (a.refundId ?? undefined) === (b.refundId ?? undefined)
  )
}

export function readValidatedRecoveryRecord(
  paymentId: string,
): RecoveryStorageResult<RefundRecoveryRecord | null> {
  try {
    if (typeof sessionStorage === 'undefined') {
      return { ok: false, error: 'sessionStorage is unavailable.' }
    }
    const raw = sessionStorage.getItem(getRecoveryStorageKey(paymentId))
    if (raw === null) return { ok: true, value: null }
    const parsed: unknown = JSON.parse(raw)
    return validateRecoveryRecord(parsed, paymentId)
  } catch (err) {
    return { ok: false, error: err instanceof Error ? err.message : 'Storage read failed.' }
  }
}

export function persistAndVerifyRecoveryRecord(
  record: RefundRecoveryRecord,
  options?: { allowSameKeyUpdate?: boolean },
): RecoveryStorageResult<RefundRecoveryRecord> {
  const selfValidation = validateRecoveryRecord(record, record.paymentId)
  if (!selfValidation.ok) return selfValidation
  const expected = selfValidation.value

  const existingRead = readValidatedRecoveryRecord(expected.paymentId)
  if (!existingRead.ok) return existingRead

  if (existingRead.value) {
    const existing = existingRead.value
    const sameLogicalOperation =
      options?.allowSameKeyUpdate
      && existing.paymentId === expected.paymentId
      && existing.idempotencyKey === expected.idempotencyKey
      && existing.invoiceId === expected.invoiceId
      && existing.amount === expected.amount
      && existing.reason === expected.reason

    if (!sameLogicalOperation) {
      return {
        ok: false,
        error: 'An existing unresolved recovery record cannot be overwritten with different operation parameters.',
      }
    }
  }

  try {
    if (typeof sessionStorage === 'undefined') {
      return { ok: false, error: 'sessionStorage is unavailable.' }
    }
    sessionStorage.setItem(getRecoveryStorageKey(expected.paymentId), JSON.stringify(expected))

    const readback = readValidatedRecoveryRecord(expected.paymentId)
    if (!readback.ok) return readback
    if (!readback.value || !areRecoveryRecordsEquivalent(readback.value, expected)) {
      return { ok: false, error: 'Persisted recovery record failed full-payload readback verification.' }
    }
    return { ok: true, value: readback.value }
  } catch (err) {
    return { ok: false, error: err instanceof Error ? err.message : 'Storage write failed.' }
  }
}

export function removeRecoveryRecordFromStorage(paymentId: string): RecoveryStorageResult<null> {
  try {
    if (typeof sessionStorage === 'undefined') {
      return { ok: false, error: 'sessionStorage is unavailable.' }
    }
    sessionStorage.removeItem(getRecoveryStorageKey(paymentId))
    return { ok: true, value: null }
  } catch (err) {
    return { ok: false, error: err instanceof Error ? err.message : 'Storage removal failed.' }
  }
}
