import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { Box, Button, Card, Chip, IconButton, InputAdornment, MenuItem, Pagination, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Tooltip, Typography } from '@mui/material'
import AddRounded from '@mui/icons-material/AddRounded'
import SearchRounded from '@mui/icons-material/SearchRounded'
import FilterAltOffRounded from '@mui/icons-material/FilterAltOffRounded'
import { api } from '../api'
import { useAuth } from '../auth'
import { useLanguage } from '../i18n'
import { ErrorState, Loading, PageHeader, StatusChip, dateOnly, money } from '../components/common'
import type { Lookups, PageResult, RequestSummary } from '../types'

const quickFilters = [
  { label: 'All', value: '' },
  { label: 'Submitted', value: 'SUBMITTED' },
  { label: 'Under review', value: 'UNDER_REVIEW' },
  { label: 'Awaiting approval', value: 'PENDING_IT_APPROVAL' },
  { label: 'Completed', value: 'COMPLETED' },
]

export default function RequestsPage() {
  const { can } = useAuth()
  const { t } = useLanguage()
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [search, setSearch] = useState(params.get('search') ?? '')
  const page = Number(params.get('page') ?? 1)
  const status = params.get('status') ?? ''
  const priority = params.get('priority') ?? ''
  const queryString = new URLSearchParams({ page: String(page), pageSize: '25', ...(params.get('search') && { search: params.get('search')! }), ...(status && { status }), ...(priority && { priority }) }).toString()
  const query = useQuery({ queryKey: ['requests', queryString], queryFn: () => api<PageResult<RequestSummary>>(`/api/v1/requests?${queryString}`) })
  const lookups = useQuery({ queryKey: ['lookups'], queryFn: () => api<Lookups>('/api/v1/lookups') })

  const applySearch = (event: React.FormEvent) => { event.preventDefault(); const next = new URLSearchParams(params); search ? next.set('search', search) : next.delete('search'); next.set('page', '1'); setParams(next) }
  const setFilter = (name: string, value: string) => { const next = new URLSearchParams(params); value ? next.set(name, value) : next.delete(name); next.set('page', '1'); setParams(next) }
  const reset = () => { setSearch(''); setParams({}) }

  return <>
    <PageHeader eyebrow={`${t('project')} / ${t('projectName')} / ${t('tickets')}`} title={t('allTickets')} description={t('ticketSearchDescription')} action={can('requests.create') && <Button variant="contained" startIcon={<AddRounded />} onClick={() => navigate('/requests/new')}>{t('createTicket')}</Button>} />
    <Card>
      <Box component="form" onSubmit={applySearch} className="table-toolbar">
        <TextField value={search} onChange={e => setSearch(e.target.value)} placeholder="Search tickets" sx={{ minWidth: { sm: 300 } }} slotProps={{ input: { startAdornment: <InputAdornment position="start"><SearchRounded fontSize="small" /></InputAdornment> } }} />
        <TextField select label="Status" value={status} onChange={e => setFilter('status', e.target.value)} sx={{ minWidth: 175 }}><MenuItem value="">All statuses</MenuItem>{lookups.data?.statuses.map(x => <MenuItem key={x.id} value={x.code}>{x.label}</MenuItem>)}</TextField>
        <TextField select label="Priority" value={priority} onChange={e => setFilter('priority', e.target.value)} sx={{ minWidth: 145 }}><MenuItem value="">All priorities</MenuItem>{['Low', 'Normal', 'High', 'Urgent'].map(x => <MenuItem key={x} value={x}>{x}</MenuItem>)}</TextField>
        <Button type="submit" variant="outlined">Search</Button>
        {params.size > 0 && <Tooltip title="Clear filters"><IconButton onClick={reset}><FilterAltOffRounded /></IconButton></Tooltip>}
      </Box>
      <Stack className="filter-pills" direction="row" gap={.5} flexWrap="wrap">
        {quickFilters.map(filter => <Button key={filter.label} size="small" className={status === filter.value ? 'is-active' : ''} onClick={() => setFilter('status', filter.value)}>{filter.label}</Button>)}
      </Stack>
      {query.isLoading ? <Loading label="Finding tickets…" /> : query.error ? <Box p={3}><ErrorState error={query.error} retry={() => query.refetch()} /></Box> : <>
        <TableContainer><Table size="small" className="ticket-table"><TableHead><TableRow><TableCell width={44}>Type</TableCell><TableCell>Key</TableCell><TableCell>Summary</TableCell><TableCell>Status</TableCell><TableCell>Priority</TableCell><TableCell>Department</TableCell><TableCell>Due</TableCell><TableCell align="right">Amount</TableCell></TableRow></TableHead>
          <TableBody>{query.data!.items.map(item => <TableRow key={item.id} hover sx={{ cursor: 'pointer' }} onClick={() => navigate(`/requests/${item.id}`)}>
            <TableCell><Tooltip title={requestTypeLabel(item.requestType)}><Box className="ticket-type">{requestTypeLabel(item.requestType)[0]}</Box></Tooltip></TableCell>
            <TableCell><Typography variant="body2" className="ticket-key">{item.requestNumber}</Typography></TableCell>
            <TableCell><Typography variant="body2" fontWeight={650}>{item.title}</Typography><Typography variant="caption" color="text.secondary">{item.vendorName}</Typography></TableCell>
            <TableCell><StatusChip status={item.status} /></TableCell>
            <TableCell><Chip size="small" variant="outlined" label={priorityLabel(item.priority)} color={String(item.priority) === 'Urgent' || item.priority === 3 ? 'error' : 'default'} /></TableCell>
            <TableCell>{item.requestingDepartment.name}</TableCell>
            <TableCell><Typography variant="body2" color={item.isOverdue ? 'error.main' : 'text.primary'} fontWeight={item.isOverdue ? 700 : 400}>{dateOnly(item.dueAt)}{item.isOverdue && ' · overdue'}</Typography></TableCell>
            <TableCell align="right">{money(item.amount, item.currency)}</TableCell>
          </TableRow>)}</TableBody></Table></TableContainer>
        {!query.data!.items.length && <Box p={6} textAlign="center"><Typography variant="h3">No tickets found</Typography><Typography color="text.secondary" mt={1}>Adjust your search or filters and try again.</Typography></Box>}
        <Stack direction="row" justifyContent="space-between" alignItems="center" p={2} borderTop="1px solid" borderColor="divider"><Typography variant="body2" color="text.secondary">{query.data!.total} ticket{query.data!.total === 1 ? '' : 's'}</Typography><Pagination size="small" page={page} count={Math.ceil(query.data!.total / 25)} onChange={(_, value) => { const next = new URLSearchParams(params); next.set('page', String(value)); setParams(next) }} /></Stack>
      </>}
    </Card>
  </>
}

const priorityLabel = (priority: RequestSummary['priority']) => typeof priority === 'number' ? ['Low', 'Normal', 'High', 'Urgent'][priority] : priority
const requestTypeLabel = (type: RequestSummary['requestType']) => typeof type === 'number' ? ['WCF', 'Invoice', 'Both'][type] : type === 'Wcf' ? 'WCF' : type
