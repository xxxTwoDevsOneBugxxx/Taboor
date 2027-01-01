import { Navigate, createFileRoute } from '@tanstack/react-router'

export const Route = createFileRoute('/_authenticated/_platformAdmin/activity')(
  {
    component: () => <Navigate to="/history" replace />,
  },
)
