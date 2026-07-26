export type User = {
  id: string
  email: string
  displayName: string
  roles: string[]
  permissions: string[]
  departments: { departmentId: string; name: string; isPrimary: boolean }[]
}

export type Status = { id: string; code: string; label: string; color: string }
export type Department = { id: string; code: string; name: string; description?: string; isActive?: boolean }
export type Person = { id: string; displayName: string; email: string }

export type RequestSummary = {
  id: string
  requestNumber: string
  requestType: 'Wcf' | 'Invoice' | 'Both' | number
  wcfNumber?: string
  invoiceNumber?: string
  vendorName: string
  amount: number
  currency: string
  title: string
  priority: 'Low' | 'Normal' | 'High' | 'Urgent' | number
  status: Status
  requestingDepartment: { id: string; name: string }
  assignedDepartment: { id: string; name: string }
  createdByUserId: string
  assignedEmployeeId?: string
  requiredApproverId?: string
  createdAt: string
  submittedAt?: string
  dueAt?: string
  completedAt?: string
  isOverdue: boolean
  version: number
}

export type RequestDetail = {
  summary: RequestSummary
  description: string
  purchaseOrderNumber?: string
  creatorName: string
  assignedEmployeeName?: string
  requiredApproverName?: string
  approvals: Array<{ id: string; approverUserId: string; approverName: string; decision: string | number; comment?: string; requestedAt: string; decidedAt?: string }>
  attachments: Array<{ id: string; originalFileName: string; contentType: string; size: number; uploaderName: string; createdAt: string }>
}

export type PageResult<T> = { items: T[]; page: number; pageSize: number; total: number }
export type Lookups = { departments: Department[]; statuses: Status[]; itManagers: Person[]; itEmployees: Person[]; users: Person[]; roles: { id: string; name: string }[] }

