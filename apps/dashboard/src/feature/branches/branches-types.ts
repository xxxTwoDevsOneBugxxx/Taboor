export const DAYS_OF_WEEK = [
  'Saturday',
  'Sunday',
  'Monday',
  'Tuesday',
  'Wednesday',
  'Thursday',
  'Friday',
] as const

export type DayOfWeek = (typeof DAYS_OF_WEEK)[number]

export interface BranchWorkingHour {
  dayOfWeek: DayOfWeek
  isOpen: boolean
  openTime?: string | null
  closeTime?: string | null
}

export interface Branch {
  id: string
  tenantId: string
  name: string
  address: string
  city?: string | null
  phone: string
  latitude?: number | null
  longitude?: number | null
  googleMapsUrl?: string | null
  isActive: boolean
  createdAt: string
  updatedAt?: string | null
  workingHours: BranchWorkingHour[]
  activeServicesCount: number
}

export interface BranchPayload {
  name: string
  address: string
  city?: string | null
  phone: string
  latitude?: number | null
  longitude?: number | null
  googleMapsUrl?: string | null
  workingHours: BranchWorkingHour[]
}

export interface BranchFilterParams {
  search?: string
  isActive?: boolean
}

export interface ResolvedMapLocation {
  latitude: number
  longitude: number
  resolvedUrl: string
  placeName?: string | null
}
