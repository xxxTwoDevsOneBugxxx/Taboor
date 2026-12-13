export function formatReportCurrency(amount: number, isArabic: boolean): string {
  const formattedNumber = new Intl.NumberFormat(
    isArabic ? 'ar-EG-u-nu-latn' : 'en-US',
    {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    },
  ).format(amount)

  return isArabic ? `${formattedNumber} ج.م.` : `EGP ${formattedNumber}`
}

export function formatReportNumber(amount: number, isArabic: boolean): string {
  return new Intl.NumberFormat(isArabic ? 'ar-EG-u-nu-latn' : 'en-US', {
    maximumFractionDigits: 0,
  }).format(amount)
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
    const formattedNumber = new Intl.NumberFormat(
      isArabic ? 'ar-EG-u-nu-latn' : 'en-US',
      {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      },
    ).format(amount)

    return isArabic
      ? {
          text: `${formattedNumber} ج.م.`,
          isNumericOrCurrency: true,
          numericPart: formattedNumber,
          unitPart: 'ج.م.',
        }
      : {
          text: `EGP ${formattedNumber}`,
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
