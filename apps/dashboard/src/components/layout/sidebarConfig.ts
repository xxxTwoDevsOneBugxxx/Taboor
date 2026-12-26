import {
  BarChart3Icon,
  BellIcon,
  CalendarClockIcon,
  CheckCircle2Icon,
  Clock3Icon,
  CrownIcon,
  KeyRoundIcon,
  LifeBuoyIcon,
  ListOrderedIcon,
  SettingsIcon,
  SlidersHorizontalIcon,
  StoreIcon,
  TicketIcon,
  UsersIcon,
  BuildingIcon,
  CreditCardIcon,
  HistoryIcon,
  LayoutDashboardIcon,
  Building2Icon,
} from 'lucide-react'
import type { LucideIcon } from 'lucide-react'

export type NavItem = {
  key: string
  url: string
  icon: LucideIcon
  badge?: string
  requiredPermission?: string
  requiredAnyPermissions?: string[]
  isFuture?: boolean
}

// Keep legacy exports for backwards-compat (if any direct imports remain)
export type SidebarItem = NavItem

export interface SidebarFlatGroup {
  type: 'flat'
  id?: string
  labelKey: string
  collapsibleGroup?: boolean
  items: SidebarItem[]
}

export interface SidebarCollapsibleGroup {
  type: 'collapsible'
  labelKey: string
  triggerKey: string
  icon: LucideIcon
  items: SidebarItem[]
}

export type SidebarSection = SidebarFlatGroup | SidebarCollapsibleGroup
export type SidebarConfig = SidebarSection[]

// --- Base item arrays (reused in tenant config) ---
export const queueItems: NavItem[] = [
  { key: 'nowServing', url: '/dashboard/queues/now-serving', icon: Clock3Icon },
  {
    key: 'activeQueues',
    url: '/dashboard/queues/active',
    icon: ListOrderedIcon,
  },
  {
    key: 'scheduled',
    url: '/dashboard/queues/scheduled',
    icon: CalendarClockIcon,
  },
  {
    key: 'completed',
    url: '/dashboard/queues/completed',
    icon: CheckCircle2Icon,
  },
]

export const managementItems: NavItem[] = [
  { key: 'customers', url: '/dashboard/customers', icon: UsersIcon },
  { key: 'services', url: '/dashboard/services', icon: TicketIcon },
  { key: 'businesses', url: '/dashboard/businesses', icon: StoreIcon },
  { key: 'reports', url: '/dashboard/reports', icon: BarChart3Icon },
]

export const systemItems: NavItem[] = [
  {
    key: 'notifications',
    url: '/dashboard/notifications',
    icon: BellIcon,
    badge: '3',
  },
  { key: 'settings', url: '/dashboard/settings', icon: SettingsIcon },
  { key: 'support', url: '/dashboard/support', icon: LifeBuoyIcon },
]

// --- Tenant (business) nav config — mirrors shipped shell ---
export const tenantNavConfig: SidebarConfig = [
  {
    type: 'flat',
    labelKey: 'groups.overview',
    items: [{ key: 'dashboard', url: '/dashboard', icon: LayoutDashboardIcon }],
  },
  {
    type: 'collapsible',
    labelKey: 'groups.queues',
    triggerKey: 'groups.queues',
    icon: Building2Icon,
    items: queueItems,
  },
  {
    type: 'flat',
    labelKey: 'groups.management',
    items: managementItems,
  },
  {
    type: 'flat',
    labelKey: 'groups.system',
    items: systemItems,
  },
]

// --- Platform admin nav config — dummy links to visually distinguish layouts ---
// These URLs map to _platformAdmin children (pathless -> /plans, /tenants, etc.)
// Intentionally distinct group labels + icons + count so you can tell shells apart at a glance.
export const platformNavConfig: SidebarConfig = [
  {
    type: 'flat',
    id: 'overview',
    labelKey: 'groups.overview',
    collapsibleGroup: true,
    items: [
      {
        key: 'dashboard',
        url: '/platform-dashboard',
        icon: LayoutDashboardIcon,
        requiredPermission: 'Platform.Dashboard.View',
      },
      {
        key: 'platformReports',
        url: '/platform-reports',
        icon: BarChart3Icon,
        requiredPermission: 'Platform.Reports.View',
      },
    ],
  },
  {
    type: 'flat',
    id: 'businessManagement',
    labelKey: 'groups.businessManagement',
    collapsibleGroup: true,
    items: [
      {
        key: 'tenants',
        url: '/tenants',
        icon: BuildingIcon,
        requiredPermission: 'Platform.Tenants.View',
      },
      {
        key: 'plans',
        url: '/plans',
        icon: CrownIcon,
        requiredPermission: 'Platform.Plans.View',
      },
      {
        key: 'subscriptions',
        url: '/subscriptions',
        icon: CreditCardIcon,
        requiredPermission: 'Platform.Subscriptions.View',
      },
    ],
  },
  {
    type: 'flat',
    id: 'billing',
    labelKey: 'items.billing',
    collapsibleGroup: true,
    items: [
      {
        key: 'billingOverview',
        url: '/billing',
        icon: BarChart3Icon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingInvoices',
        url: '/billing/invoices',
        icon: ListOrderedIcon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingPayments',
        url: '/billing/payments',
        icon: CreditCardIcon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingRefunds',
        url: '/billing/refunds',
        icon: HistoryIcon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingDisputes',
        url: '/billing/disputes',
        icon: LifeBuoyIcon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingReconciliation',
        url: '/billing/reconciliation',
        icon: CheckCircle2Icon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingGateways',
        url: '/billing/gateways',
        icon: SlidersHorizontalIcon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingJobs',
        url: '/billing/jobs',
        icon: Clock3Icon,
        requiredPermission: 'Platform.Billing.View',
      },
      {
        key: 'billingSettings',
        url: '/billing/settings',
        icon: SettingsIcon,
        requiredPermission: 'Platform.Billing.View',
      },
    ],
  },
  {
    type: 'flat',
    id: 'accessManagement',
    labelKey: 'groups.accessManagement',
    collapsibleGroup: true,
    items: [
      {
        key: 'users',
        url: '/users',
        icon: UsersIcon,
        requiredPermission: 'Platform.Users.View',
      },
      {
        key: 'roles',
        url: '/roles',
        icon: KeyRoundIcon,
        requiredPermission: 'Platform.Roles.View',
      },
    ],
  },
  {
    type: 'flat',
    id: 'customerSupport',
    labelKey: 'groups.customerSupport',
    collapsibleGroup: true,
    items: [
      {
        key: 'supportTickets',
        url: '/support-tickets',
        icon: TicketIcon,
        requiredAnyPermissions: [
          'Platform.Support.ViewAll',
          'Platform.Support.ViewAssigned',
          'Platform.Support.ViewUnassigned',
        ],
      },
      {
        key: 'supportReports',
        url: '/support-tickets/reports',
        icon: BarChart3Icon,
        requiredPermission: 'Platform.Support.ViewReports',
      },
      {
        key: 'supportSettings',
        url: '/support-tickets/settings',
        icon: SettingsIcon,
        requiredPermission: 'Platform.Support.ManageSettings',
      },
    ],
  },
  {
    type: 'flat',
    id: 'platformManagement',
    labelKey: 'groups.platformManagement',
    collapsibleGroup: true,
    items: [
      {
        key: 'features',
        url: '/features',
        icon: SlidersHorizontalIcon,
        requiredPermission: 'Platform.Features.View',
      },
      {
        key: 'history',
        url: '/history',
        icon: HistoryIcon,
        requiredPermission: 'Platform.History.View',
      },
      {
        key: 'platformSettings',
        url: '/platform-settings',
        icon: SettingsIcon,
        requiredPermission: 'Platform.Settings.View',
      },
    ],
  },
]

export const PLATFORM_PATHS = [
  ...platformNavConfig.flatMap((section) =>
    section.items.filter((item) => !item.isFuture).map((item) => item.url),
  ),
  '/audit-logs',
  '/activity',
  '/support-tickets/reports',
  '/support-tickets/settings',
]
