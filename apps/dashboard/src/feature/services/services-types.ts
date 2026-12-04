export interface ServiceBranchAssignment {
  branchId: string
  branchName: string
  branchIsActive: boolean
  isActive: boolean
}

export interface Service {
  id: string
  tenantId: string
  name: string
  description?: string | null
  ticketPrefix: string
  estimatedDurationMinutes: number
  price?: number | null
  isActive: boolean
  createdAt: string
  updatedAt?: string | null
  branches: ServiceBranchAssignment[]
}

export interface ServicePayload {
  name: string
  description?: string | null
  ticketPrefix: string
  estimatedDurationMinutes: number
  price?: number | null
  branchIds?: string[]
}

export interface ServiceFilterParams {
  search?: string
  isActive?: boolean
  branchId?: string
}
