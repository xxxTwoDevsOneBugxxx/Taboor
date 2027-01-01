import { beforeEach, describe, expect, it, vi } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { Route as AcceptInvitationRoute } from '#/routes/accept-invitation'
import { Route as VerifyEmailChangeRoute } from '#/routes/verify-email-change'
import { rolesServer } from '#/test/msw/roles-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

const mockNavigate = vi.fn()
let mockSearch: Record<string, string | undefined> = {}

vi.mock('@tanstack/react-router', () => ({
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => (
    <a href={to}>{children}</a>
  ),
  useNavigate: () => mockNavigate,
  createFileRoute: () => (opts: { component: React.ComponentType }) => ({
    options: opts,
    useSearch: () => mockSearch,
  }),
}))

describe('Public Invitation & Email Change Routes', () => {
  beforeEach(() => {
    mockNavigate.mockReset()
    mockSearch = {}
  })

  it('shows missing token state when accept-invitation has no token', () => {
    const Component = AcceptInvitationRoute.options.component as React.ComponentType
    renderWithProviders(<Component />)
    expect(screen.getByText('Missing Invitation Link')).toBeInTheDocument()
  })

  it('shows invalid state for invalid invitation token', async () => {
    mockSearch = { token: 'expired-token' }
    const Component = AcceptInvitationRoute.options.component as React.ComponentType
    renderWithProviders(<Component />)

    expect(
      await screen.findByText('Invitation Unavailable'),
    ).toBeInTheDocument()
  })

  it('validates password and activates account for valid invitation token', async () => {
    const user = userEvent.setup()
    mockSearch = { token: 'valid-token' }
    const Component = AcceptInvitationRoute.options.component as React.ComponentType
    renderWithProviders(<Component />)

    expect(await screen.findByText('karim@taboor.com')).toBeInTheDocument()

    // Submit empty -> validation error
    await user.click(screen.getByRole('button', { name: /Activate Account/i }))
    expect(
      await screen.findByText('Password must be at least 8 characters.'),
    ).toBeInTheDocument()

    await user.type(screen.getByLabelText('New Password'), 'StrongPass1!')
    await user.type(screen.getByLabelText('Confirm Password'), 'StrongPass1!')
    await user.click(screen.getByRole('button', { name: /Activate Account/i }))

    expect(await screen.findByText('Account Activated')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Go to Sign In/i }))
    expect(mockNavigate).toHaveBeenCalledWith({ to: '/login' })
  })

  it('verifies email change token and handles invalid/missing tokens', async () => {
    mockSearch = {}
    const VerifyComponent = VerifyEmailChangeRoute.options.component as React.ComponentType
    renderWithProviders(<VerifyComponent />)
    expect(screen.getByText('Verification Failed')).toBeInTheDocument()

    rolesServer.use(
      http.post(/\/invitations\/verify-email-change(\?|$)/, () =>
        HttpResponse.json({ success: true, data: null }),
      ),
    )
    mockSearch = { token: 'valid-email-token' }
    renderWithProviders(<VerifyComponent />)

    await waitFor(() => {
      expect(screen.getByText('Email Address Updated')).toBeInTheDocument()
    })

    rolesServer.use(
      http.post(/\/invitations\/verify-email-change(\?|$)/, () =>
        HttpResponse.json(
          { success: false, message: 'Email change token expired' },
          { status: 400 },
        ),
      ),
    )
    mockSearch = { token: 'expired-email-token' }
    renderWithProviders(<VerifyComponent />)

    await waitFor(() => {
      expect(screen.getAllByText('Verification Failed').length).toBeGreaterThanOrEqual(1)
    })
  })
})
