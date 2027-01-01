export type ExportFormat = 'Csv' | 'Excel' | 'Pdf' | 'Word'

export type ExportScope = 'CompleteReport' | 'FilteredTable' | 'CurrentPage'

export interface ExportColumnOption {
  key: string
  label: string
  dataType: string
  isDefault: boolean
}

export interface ExportMetadata {
  moduleKey: string
  supportsCompleteReport: boolean
  supportsCharts: boolean
  supportedFormats: ExportFormat[]
  supportedScopes: ExportScope[]
  columns: ExportColumnOption[]
}

export interface ExportRequestParameters {
  preset?: string
  startDate?: string
  endDate?: string
  compare?: boolean
  search?: string
  sortBy?: string
  sortDescending?: boolean
  pageNumber?: number
  pageSize?: number
  subTab?: string
  filters?: Record<string, string | null | undefined>
  selectedColumns?: string[]
  includeCharts?: boolean
}
