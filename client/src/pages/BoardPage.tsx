import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router-dom'
import { Alert, Avatar, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Paper, Snackbar, Stack, TextField, Tooltip, Typography } from '@mui/material'
import AddRounded from '@mui/icons-material/AddRounded'
import InfoOutlined from '@mui/icons-material/InfoOutlined'
import TableRowsRounded from '@mui/icons-material/TableRowsRounded'
import { api, post } from '../api'
import { useAuth } from '../auth'
import { useLanguage } from '../i18n'
import { ErrorState, Loading, PageHeader, dateOnly } from '../components/common'
import type { Lookups, PageResult, RequestSummary } from '../types'

type Column = { key: string; labelKey: string; color: string; statuses: string[] }
type Notice = { severity: 'success' | 'error'; text: string } | null

const columns: Column[] = [
  { key: 'draft', labelKey: 'draft', color: '#6b778c', statuses: ['DRAFT'] },
  { key: 'submitted', labelKey: 'submitted', color: '#2563eb', statuses: ['SUBMITTED'] },
  { key: 'review', labelKey: 'underReview', color: '#7c3aed', statuses: ['UNDER_REVIEW'] },
  { key: 'information', labelKey: 'needsInformation', color: '#d97706', statuses: ['MORE_INFORMATION_REQUIRED'] },
  { key: 'approval', labelKey: 'awaitingApproval', color: '#e67e22', statuses: ['PENDING_IT_APPROVAL', 'PENDING_DEPARTMENT_APPROVAL'] },
  { key: 'approved', labelKey: 'approved', color: '#159570', statuses: ['APPROVED'] },
  { key: 'progress', labelKey: 'inProgress', color: '#0f7c8b', statuses: ['IN_PROGRESS'] },
  { key: 'done', labelKey: 'done', color: '#44546f', statuses: ['COMPLETED', 'REJECTED', 'CANCELLED'] },
]

export default function BoardPage() {
  const { user, can, hasRole } = useAuth()
  const { t } = useLanguage()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [draggingId, setDraggingId] = useState<string | null>(null)
  const [dropColumn, setDropColumn] = useState<string | null>(null)
  const [approvalTicket, setApprovalTicket] = useState<RequestSummary | null>(null)
  const [approverId, setApproverId] = useState('')
  const [comment, setComment] = useState('')
  const [notice, setNotice] = useState<Notice>(null)

  const tickets = useQuery({
    queryKey: ['board-requests'],
    queryFn: () => api<PageResult<RequestSummary>>('/api/v1/requests?page=1&pageSize=100'),
  })
  const lookups = useQuery({ queryKey: ['lookups'], queryFn: () => api<Lookups>('/api/v1/lookups') })

  const move = useMutation({
    mutationFn: ({ ticket, path, body }: { ticket: RequestSummary; path: string; body?: Record<string, unknown> }) =>
      post(`/api/v1/requests/${ticket.id}/${path}`, body ?? { version: ticket.version }),
    onSuccess: async () => {
      setApprovalTicket(null); setApproverId(''); setComment('')
      setNotice({ severity: 'success', text: 'Ticket moved successfully.' })
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['board-requests'] }),
        queryClient.invalidateQueries({ queryKey: ['requests'] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ])
    },
    onError: error => setNotice({ severity: 'error', text: error instanceof Error ? error.message : 'The ticket could not be moved.' }),
  })

  const canAdvance = (ticket: RequestSummary) => {
    const admin = hasRole('System Administrator')
    switch (ticket.status.code) {
      case 'DRAFT': return admin || ticket.createdByUserId === user!.id
      case 'SUBMITTED': return admin || hasRole('IT Employee')
      case 'UNDER_REVIEW': return admin || ticket.assignedEmployeeId === user!.id
      case 'MORE_INFORMATION_REQUIRED': return admin || ticket.createdByUserId === user!.id
      case 'PENDING_IT_APPROVAL': return admin || ticket.requiredApproverId === user!.id
      case 'APPROVED':
      case 'IN_PROGRESS': return admin || can('requests.complete')
      default: return false
    }
  }

  const handleDrop = (column: Column, event: React.DragEvent) => {
    event.preventDefault()
    setDropColumn(null)
    const id = event.dataTransfer.getData('text/plain') || draggingId
    const ticket = tickets.data?.items.find(item => item.id === id)
    if (!ticket) return
    const status = ticket.status.code
    if (column.statuses.includes(status)) return

    const transition = transitionFor(status, column.key)
    if (!transition) {
      setNotice({ severity: 'error', text: 'That move is not available in the configured workflow. Use the ticket page for other actions.' })
      return
    }
    if (transition === 'request-approval') {
      setApprovalTicket(ticket); setApproverId(''); setComment('')
      return
    }
    const body = transition === 'approvals/approve'
      ? { comment: 'Approved from the workflow board.', version: ticket.version }
      : { version: ticket.version }
    move.mutate({ ticket, path: transition, body })
  }

  if (tickets.isLoading) return <Loading label="Loading the workflow board…" />
  if (tickets.error) return <ErrorState error={tickets.error} retry={() => tickets.refetch()} />

  return <>
    <PageHeader
      eyebrow={`${t('project')} / ${t('projectName')} / ${t('board')}`}
      title={t('workflowBoard')}
      description={t('boardDescription')}
      action={<Stack direction="row" gap={1}>{can('requests.create') && <Button variant="contained" startIcon={<AddRounded />} onClick={() => navigate('/requests/new')}>{t('createTicket')}</Button>}<Button variant="outlined" startIcon={<TableRowsRounded />} onClick={() => navigate('/requests')}>{t('tableView')}</Button></Stack>}
    />
    <Box className="board-help"><InfoOutlined fontSize="small" color="primary" /><Typography variant="body2">{t('dragHelp')}</Typography><Chip size="small" label={`${tickets.data!.total} ${t('visibleTickets')}`} sx={{ ml: 'auto' }} /></Box>
    <Box className="board-shell">
      <Box className="board-grid">
        {columns.map(column => {
          const items = tickets.data!.items.filter(ticket => column.statuses.includes(ticket.status.code))
          return <Paper
            key={column.key}
            elevation={0}
            className={`board-column${dropColumn === column.key ? ' drag-over' : ''}`}
            onDragOver={event => { event.preventDefault(); if (draggingId) setDropColumn(column.key) }}
            onDrop={event => handleDrop(column, event)}
          >
            <Box className="board-column-header"><Box className="board-column-title"><span className="board-column-dot" style={{ background: column.color }} /><Typography variant="overline" fontWeight={800} noWrap>{t(column.labelKey)}</Typography></Box><Chip size="small" label={items.length} /></Box>
            {items.map(ticket => <Tooltip key={ticket.id} title={canAdvance(ticket) ? 'Drag to the next workflow stage' : 'Open the ticket to view available actions'} placement="top" arrow>
              <Box
                className={`board-card${draggingId === ticket.id ? ' is-dragging' : ''}`}
                draggable={canAdvance(ticket) && !move.isPending}
                onDragStart={event => { setDraggingId(ticket.id); event.dataTransfer.effectAllowed = 'move'; event.dataTransfer.setData('text/plain', ticket.id) }}
                onDragEnd={() => { setDraggingId(null); setDropColumn(null) }}
                onClick={() => navigate(`/requests/${ticket.id}`)}
              >
                <Stack direction="row" alignItems="center" gap={1}><Box className="ticket-type">{requestTypeLabel(ticket.requestType)[0]}</Box><Typography className="board-card-key">{ticket.requestNumber}</Typography>{ticket.isOverdue && <Chip size="small" color="error" label="Overdue" sx={{ ml: 'auto' }} />}</Stack>
                <Typography className="board-card-title">{ticket.title}</Typography>
                <Typography variant="caption" color="text.secondary" display="block" mt={.5} noWrap>{ticket.vendorName}</Typography>
                <Box className="board-card-meta"><Chip size="small" variant="outlined" label={priorityLabel(ticket.priority)} color={priorityLabel(ticket.priority) === 'Urgent' ? 'error' : 'default'} /><Tooltip title={`Requesting department: ${ticket.requestingDepartment.name}`}><Avatar sx={{ width: 26, height: 26, bgcolor: '#e7f7f8', color: '#103a6c', fontSize: '.68rem', fontWeight: 800 }}>{initials(ticket.requestingDepartment.name)}</Avatar></Tooltip></Box>
                {ticket.dueAt && <Typography variant="caption" color={ticket.isOverdue ? 'error.main' : 'text.secondary'} display="block" mt={1}>Due {dateOnly(ticket.dueAt)}</Typography>}
              </Box>
            </Tooltip>)}
            {!items.length && <Box py={5} px={2} textAlign="center"><Typography variant="body2" color="text.secondary">{t('noTickets')}</Typography></Box>}
          </Paper>
        })}
      </Box>
    </Box>

    <Dialog open={Boolean(approvalTicket)} onClose={() => !move.isPending && setApprovalTicket(null)} fullWidth maxWidth="sm">
      <DialogTitle>Request IT Manager approval</DialogTitle>
      <DialogContent><Stack gap={2} pt={1}>
        <Alert severity="info">Choose the pre-approved manager for {approvalTicket?.requestNumber}. This keeps the same controlled approval workflow as the ticket page.</Alert>
        <TextField select label="IT Manager" value={approverId} onChange={event => setApproverId(event.target.value)} fullWidth disabled={lookups.isLoading}>{lookups.data?.itManagers.map(person => <MenuItem key={person.id} value={person.id}>{person.displayName} · {person.email}</MenuItem>)}</TextField>
        <TextField multiline minRows={3} label="Comment (optional)" value={comment} onChange={event => setComment(event.target.value)} fullWidth />
      </Stack></DialogContent>
      <DialogActions><Button onClick={() => setApprovalTicket(null)} disabled={move.isPending}>Cancel</Button><Button variant="contained" disabled={!approverId || move.isPending} onClick={() => approvalTicket && move.mutate({ ticket: approvalTicket, path: 'request-approval', body: { approverUserId: approverId, comment, version: approvalTicket.version } })}>{move.isPending ? 'Moving…' : 'Request approval'}</Button></DialogActions>
    </Dialog>

    <Snackbar open={Boolean(notice)} autoHideDuration={5000} onClose={() => setNotice(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}>{notice ? <Alert severity={notice.severity} variant="filled" onClose={() => setNotice(null)}>{notice.text}</Alert> : undefined}</Snackbar>
  </>
}

function transitionFor(status: string, targetColumn: string) {
  const transitions: Record<string, Record<string, string>> = {
    DRAFT: { submitted: 'submit' },
    SUBMITTED: { review: 'claim' },
    MORE_INFORMATION_REQUIRED: { review: 'information-supplied' },
    UNDER_REVIEW: { approval: 'request-approval' },
    PENDING_IT_APPROVAL: { approved: 'approvals/approve' },
    APPROVED: { progress: 'start' },
    IN_PROGRESS: { done: 'complete' },
  }
  return transitions[status]?.[targetColumn]
}

const priorityLabel = (priority: RequestSummary['priority']) => typeof priority === 'number' ? ['Low', 'Normal', 'High', 'Urgent'][priority] : priority
const requestTypeLabel = (type: RequestSummary['requestType']) => typeof type === 'number' ? ['WCF', 'Invoice', 'Both'][type] : type === 'Wcf' ? 'WCF' : type
const initials = (value: string) => value.split(/\s+/).map(word => word[0]).slice(0, 2).join('').toUpperCase()
