import { Navigate, createFileRoute } from '@tanstack/react-router'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/audit-logs',
)({
  component: () => <Navigate to="/history" replace />,
})
