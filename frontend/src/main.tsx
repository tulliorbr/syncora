import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import * as TooltipPrimitive from '@radix-ui/react-tooltip'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createBrowserRouter, RouterProvider } from 'react-router'
import { Toaster } from 'sonner'
import { AppLayout } from './app/AppLayout'
import { isApiError } from './lib/api'
import './index.css'

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: (count, e) => !(isApiError(e) && e.status >= 400 && e.status < 500) && count < 2,
      refetchOnWindowFocus: false,
    },
    mutations: { retry: false }, // the HTTP client already retries transient failures with the same Idempotency-Key
  },
})

// Routes are code-split (NFR-PERF-008): the board (dnd-kit) and auth/org pages load on demand.
const auth = () => import('./features/auth/AuthPages')
const orgs = () => import('./features/orgs/OrgPages')
const router = createBrowserRouter([
  { path: '/login', lazy: () => auth().then((m) => ({ Component: m.LoginPage })) },
  { path: '/signup', lazy: () => auth().then((m) => ({ Component: m.SignupPage })) },
  { path: '/invite/:token', lazy: () => import('./features/invitations/InvitePage').then((m) => ({ Component: m.InvitePage })) },
  {
    element: <AppLayout />,
    children: [
      { index: true, lazy: () => orgs().then((m) => ({ Component: m.HomeRedirect })) },
      { path: 'onboarding', lazy: () => orgs().then((m) => ({ Component: m.OnboardingPage })) },
      { path: 'o/:orgId', lazy: () => orgs().then((m) => ({ Component: m.DashboardPage })) },
      { path: 'p/:projectId', lazy: () => orgs().then((m) => ({ Component: m.ProjectRedirect })) },
      { path: 'p/:projectId/b/:boardId', lazy: () => import('./features/board/BoardPage').then((m) => ({ Component: m.BoardPage })) },
      { path: '*', lazy: () => orgs().then((m) => ({ Component: m.NotFound })) },
    ],
  },
])

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <TooltipPrimitive.Provider>
        <RouterProvider router={router} />
        <Toaster richColors closeButton position="bottom-right" />
      </TooltipPrimitive.Provider>
    </QueryClientProvider>
  </StrictMode>,
)
