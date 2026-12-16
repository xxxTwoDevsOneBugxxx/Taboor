import {
  formatPlatformCurrency,
  formatPlatformNumber,
  getActivePlatformLocalization,
} from '#/lib/platform-format'

export function formatReportCurrency(amount: number, isArabic: boolean): string {
  return formatPlatformCurrency(amount, isArabic ? 'ar' : 'en')
}

export function formatReportNumber(amount: number, isArabic: boolean): string {
  return formatPlatformNumber(
    amount,
    isArabic ? 'ar' : 'en',
    getActivePlatformLocalization(),
    { maximumFractionDigits: 0 },
  )
}

export function formatLandingMetric(
  displayValue: string,
  numericValue: number | null | undefined,
  valueType: string | undefined,
  isArabic: boolean,
): {
  text: string
  isNumericOrCurrency: boolean
  numericPart?: string
  unitPart?: string
} {
  const buildCurrency = (amount: number) => {
    const formattedNumber = formatPlatformNumber(
      amount,
      isArabic ? 'ar' : 'en',
      getActivePlatformLocalization(),
      {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      },
    )
    const activeCurrency = (
      getActivePlatformLocalization().defaultCurrency || 'EGP'
    ).toUpperCase()
    const unit = activeCurrency === 'EGP' ? (isArabic ? 'ج.م.' : 'EGP') : activeCurrency

    return isArabic
      ? {
          text: `${formattedNumber} ${unit}`,
          isNumericOrCurrency: true,
          numericPart: formattedNumber,
          unitPart: unit,
        }
      : {
          text: `${unit} ${formattedNumber}`,
          isNumericOrCurrency: true,
        }
  }

  if (valueType === 'currency') {
    if (numericValue !== null && numericValue !== undefined) {
      return buildCurrency(numericValue)
    }
    const parsed = Number(displayValue.replace(/[^0-9.-]/g, ''))
    if (!Number.isNaN(parsed) && /egp/i.test(displayValue)) {
      return buildCurrency(parsed)
    }
  }

  if (
    valueType === 'number' &&
    numericValue !== null &&
    numericValue !== undefined
  ) {
    return {
      text: formatReportNumber(numericValue, isArabic),
      isNumericOrCurrency: true,
    }
  }

  // Fallback for legacy/mocked currency strings like "4,500 EGP" or "78,780.00 EGP"
  if (/\bEGP\b/i.test(displayValue)) {
    const parsed = Number(displayValue.replace(/[^0-9.-]/g, ''))
    if (!Number.isNaN(parsed)) {
      return buildCurrency(parsed)
    }
  }

  const isNumeric = /^[\d,.\s+-]+$/.test(displayValue.trim())
  return { text: displayValue, isNumericOrCurrency: isNumeric }
}
