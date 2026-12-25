import type { BillingEnvironment } from '../billing-types'

const VALID_INVOICE_STATUSES = [
  'Draft',
  'Unpaid',
  'PartiallyPaid',
  'Paid',
  'Overdue',
  'Void',
] as const

const VALID_PAYMENT_STATUSES = [
  'Pending',
  'Succeeded',
  'Failed',
  'Unknown',
  'PartiallyRefunded',
  'Refunded',
] as const

const VALID_REFUND_STATUSES = ['Requested', 'Pending', 'Confirmed', 'Failed', 'Unknown'] as const

const VALID_DISPUTE_STATUSES = ['Opened', 'UnderReview', 'Won', 'Lost', 'Closed'] as const

const VALID_JOB_STATUSES = ['Scheduled', 'Pending', 'Running', 'Completed', 'Failed'] as const

export interface BillingEnvironmentSearch {
  environment?: BillingEnvironment
}

export interface BillingInvoicesSearch extends BillingEnvironmentSearch {
  status?: (typeof VALID_INVOICE_STATUSES)[number]
  currency?: string
}

export interface BillingPaymentsSearch extends BillingEnvironmentSearch {
  status?: (typeof VALID_PAYMENT_STATUSES)[number]
  currency?: string
}

export interface BillingRefundsSearch extends BillingEnvironmentSearch {
  status?: (typeof VALID_REFUND_STATUSES)[number]
  currency?: string
}

export interface BillingDisputesSearch extends BillingEnvironmentSearch {
  status?: (typeof VALID_DISPUTE_STATUSES)[number]
  currency?: string
}

export type BillingReconciliationSearch = BillingEnvironmentSearch

export interface BillingJobsSearch extends BillingEnvironmentSearch {
  status?: (typeof VALID_JOB_STATUSES)[number]
}

function parseEnvironment(value: unknown): BillingEnvironment | undefined {
  if (typeof value !== 'string') return undefined
  const trimmed = value.trim()
  return trimmed === 'Live' || trimmed === 'Test' ? trimmed : undefined
}

function parseCurrency(value: unknown): string | undefined {
  if (typeof value !== 'string') return undefined
  const trimmed = value.trim().toUpperCase()
  return /^[A-Z]{3}$/.test(trimmed) ? trimmed : undefined
}

function parseEnum<T extends string>(value: unknown, allowed: readonly T[]): T | undefined {
  if (typeof value !== 'string') return undefined
  const trimmed = value.trim()
  return (allowed as readonly string[]).includes(trimmed) ? (trimmed as T) : undefined
}

export function validateBillingInvoicesSearch(search: Record<string, unknown>): BillingInvoicesSearch {
  const result: BillingInvoicesSearch = {}
  const status = parseEnum(search.status, VALID_INVOICE_STATUSES)
  const environment = parseEnvironment(search.environment)
  const currency = parseCurrency(search.currency)
  if (status) result.status = status
  if (environment) result.environment = environment
  if (currency) result.currency = currency
  return result
}

export function validateBillingPaymentsSearch(search: Record<string, unknown>): BillingPaymentsSearch {
  const result: BillingPaymentsSearch = {}
  const status = parseEnum(search.status, VALID_PAYMENT_STATUSES)
  const environment = parseEnvironment(search.environment)
  const currency = parseCurrency(search.currency)
  if (status) result.status = status
  if (environment) result.environment = environment
  if (currency) result.currency = currency
  return result
}

export function validateBillingRefundsSearch(search: Record<string, unknown>): BillingRefundsSearch {
  const result: BillingRefundsSearch = {}
  const status = parseEnum(search.status, VALID_REFUND_STATUSES)
  const environment = parseEnvironment(search.environment)
  const currency = parseCurrency(search.currency)
  if (status) result.status = status
  if (environment) result.environment = environment
  if (currency) result.currency = currency
  return result
}

export function validateBillingDisputesSearch(search: Record<string, unknown>): BillingDisputesSearch {
  const result: BillingDisputesSearch = {}
  const status = parseEnum(search.status, VALID_DISPUTE_STATUSES)
  const environment = parseEnvironment(search.environment)
  const currency = parseCurrency(search.currency)
  if (status) result.status = status
  if (environment) result.environment = environment
  if (currency) result.currency = currency
  return result
}

export function validateBillingReconciliationSearch(
  search: Record<string, unknown>,
): BillingReconciliationSearch {
  const result: BillingReconciliationSearch = {}
  const environment = parseEnvironment(search.environment)
  if (environment) result.environment = environment
  return result
}

export function validateBillingJobsSearch(search: Record<string, unknown>): BillingJobsSearch {
  const result: BillingJobsSearch = {}
  const status = parseEnum(search.status, VALID_JOB_STATUSES)
  const environment = parseEnvironment(search.environment)
  if (status) result.status = status
  if (environment) result.environment = environment
  return result
}
