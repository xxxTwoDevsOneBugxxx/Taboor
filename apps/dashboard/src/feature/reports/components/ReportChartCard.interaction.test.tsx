import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { I18nextProvider } from 'react-i18next'
import i18n from '#/lib/i18n'
import { ReportChartCard } from './ReportChartCard'

afterEach(cleanup)

describe('report chart interactions', () => {
  it('shows the selected donut segment on hover and keyboard focus', () => {
    render(
      <I18nextProvider i18n={i18n}>
        <ReportChartCard chart={{
          key: 'distribution', title: 'Distribution', chartType: 'donut',
          points: [{ key: 'active', label: 'Active', value: 4 }, { key: 'expired', label: 'Expired', value: 6 }],
        }} />
      </I18nextProvider>,
    )
    const segment = screen.getByRole('button', { name: 'Active: 4 (40%)' })
    fireEvent.pointerEnter(segment)
    const detail = screen.getAllByText('40%', { selector: 'bdi' }).find((element) => element.closest('[aria-live]'))!.closest('[aria-live]')!
    expect(within(detail).getByText('Active')).toBeTruthy()
    expect(within(detail).getByText('4')).toBeTruthy()
    fireEvent.pointerLeave(segment)
    fireEvent.focus(segment)
    expect(screen.getAllByText('40%', { selector: 'bdi' }).some((element) => element.closest('[aria-live]'))).toBe(true)
  })

  it('shows the focused line point and its value', () => {
    render(
      <I18nextProvider i18n={i18n}>
        <ReportChartCard chart={{
          key: 'growth', title: 'Growth', chartType: 'line', primarySeriesLabel: 'Growth',
          points: [{ key: 'one', label: 'Day one', value: 3 }, { key: 'two', label: 'Day two', value: 8 }],
        }} />
      </I18nextProvider>,
    )
    fireEvent.focus(screen.getByLabelText('Day one: 3'))
    expect(within(screen.getByRole('tooltip')).getByText('Day one')).toBeTruthy()
    expect(within(screen.getByRole('tooltip')).getByText('Growth: 3')).toBeTruthy()
  })

  it('formats donut percentages in Arabic', async () => {
    await i18n.changeLanguage('ar')
    try {
      render(
        <I18nextProvider i18n={i18n}>
          <ReportChartCard chart={{
            key: 'distribution', title: 'التوزيع', chartType: 'donut',
            points: [{ key: 'active', label: 'نشط', value: 4 }, { key: 'expired', label: 'منتهي', value: 6 }],
          }} />
        </I18nextProvider>,
      )
      const percentage = new Intl.NumberFormat('ar-EG', { style: 'percent', maximumFractionDigits: 0 }).format(0.4)
      const segment = screen.getByRole('button', { name: `نشط: ٤ (${percentage})` })
      fireEvent.pointerEnter(segment)
      expect(screen.getAllByText(percentage).length).toBeGreaterThan(0)
    } finally {
      await i18n.changeLanguage('en')
    }
  })
})
