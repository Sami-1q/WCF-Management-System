import { useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams } from 'react-router-dom'
import { Alert, Avatar, Box, Button, Card, CardContent, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Divider, FormControlLabel, Grid, IconButton, List, ListItem, ListItemAvatar, ListItemText, MenuItem, Paper, Stack, Switch, Tab, Tabs, TextField, Tooltip, Typography } from '@mui/material'
import ArrowBackRounded from '@mui/icons-material/ArrowBackRounded'
import SendRounded from '@mui/icons-material/SendRounded'
import PersonAddAltRounded from '@mui/icons-material/PersonAddAltRounded'
import ApprovalRounded from '@mui/icons-material/ApprovalRounded'
import CheckCircleRounded from '@mui/icons-material/CheckCircleRounded'
import CancelRounded from '@mui/icons-material/CancelRounded'
import HelpRounded from '@mui/icons-material/HelpRounded'
import PlayArrowRounded from '@mui/icons-material/PlayArrowRounded'
import TaskAltRounded from '@mui/icons-material/TaskAltRounded'
import UploadFileRounded from '@mui/icons-material/UploadFileRounded'
import DownloadRounded from '@mui/icons-material/DownloadRounded'
import AttachFileRounded from '@mui/icons-material/AttachFileRounded'
import ChatBubbleOutlineRounded from '@mui/icons-material/ChatBubbleOutlineRounded'
import HistoryRounded from '@mui/icons-material/HistoryRounded'
import { api, post } from '../api'
import { useAuth } from '../auth'
import { ErrorState, Loading, PageHeader, StatusChip, dateOnly, dateTime, money } from '../components/common'
import type { Lookups, RequestDetail, RequestSummary } from '../types'

type Comment = { id: string; parentCommentId?: string; authorName: string; authorUserId: string; body: string; visibility: number | string; createdAt: string }
type Timeline = { id: string; type: string; description: string; actorName: string; createdAt: string }[]

export default function RequestDetailPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const client = useQueryClient()
  const { user, can, hasRole } = useAuth()
  const detail = useQuery({ queryKey: ['request', id], queryFn: () => api<RequestDetail>(`/api/v1/requests/${id}`) })
  const comments = useQuery({ queryKey: ['request-comments', id], queryFn: () => api<Comment[]>(`/api/v1/requests/${id}/comments`) })
  const timeline = useQuery({ queryKey: ['request-timeline', id], queryFn: () => api<Timeline>(`/api/v1/requests/${id}/timeline`) })
  const lookups = useQuery({ queryKey: ['lookups'], queryFn: () => api<Lookups>('/api/v1/lookups') })
  const [tab, setTab] = useState(0)
  const [dialog, setDialog] = useState<'approval' | 'approve' | 'reject' | 'more-information' | 'assign' | null>(null)
  const [comment, setComment] = useState('')
  const [selectedUser, setSelectedUser] = useState('')
  const [commentText, setCommentText] = useState('')
  const [internal, setInternal] = useState(false)
  const [error, setError] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)
  const refresh = async () => { await Promise.all([client.invalidateQueries({ queryKey: ['request', id] }), client.invalidateQueries({ queryKey: ['request-comments', id] }), client.invalidateQueries({ queryKey: ['request-timeline', id] }), client.invalidateQueries({ queryKey: ['dashboard'] })]) }
  const action = useMutation({ mutationFn: ({ path, body }: { path: string; body: unknown }) => post<RequestSummary>(`/api/v1/requests/${id}/${path}`, body), onSuccess: async () => { setDialog(null); setComment(''); setSelectedUser(''); setError(''); await refresh() }, onError: err => setError(err instanceof Error ? err.message : 'Action failed.') })
  const addComment = useMutation({ mutationFn: () => post(`/api/v1/requests/${id}/comments`, { body: commentText, visibility: internal ? 1 : 0, mentionUserIds: [], visibleDepartmentIds: internal ? user?.departments.map(x => x.departmentId) : [], visibleRoleIds: [] }), onSuccess: async () => { setCommentText(''); await refresh() }, onError: err => setError(err instanceof Error ? err.message : 'Comment failed.') })

  if (detail.isLoading) return <Loading label="Opening request…" />
  if (detail.error) return <ErrorState error={detail.error} retry={() => detail.refetch()} />
  const item = detail.data!
  const request = item.summary
  const status = request.status.code
  const isOwner = request.createdByUserId === user?.id
  const isAssignee = request.assignedEmployeeId === user?.id
  const isApprover = request.requiredApproverId === user?.id
  const admin = hasRole('System Administrator')
  const priority = typeof request.priority === 'number' ? ['Low', 'Normal', 'High', 'Urgent'][request.priority] : request.priority

  const execute = (path: string) => action.mutate({ path, body: { version: request.version } })
  const upload = async (file?: File) => {
    if (!file) return
    const form = new FormData(); form.append('file', file); setError('')
    try { await api(`/api/v1/requests/${id}/attachments`, { method: 'POST', body: form }); await refresh() }
    catch (err) { setError(err instanceof Error ? err.message : 'Upload failed.') }
  }

  return <Box className="issue-view">
    <Button startIcon={<ArrowBackRounded />} onClick={() => navigate('/requests')} sx={{ mb: 1 }}>Tickets</Button>
    <Box dir="auto"><PageHeader eyebrow={`Workflow Service Desk / ${request.requestNumber}`} title={request.title} description={`${item.creatorName} · ${request.requestingDepartment.name} · Created ${dateOnly(request.createdAt)}`} action={<Stack direction="row" gap={1} flexWrap="wrap"><StatusChip status={request.status} /><Chip size="small" variant="outlined" label={priority} color={priority === 'Urgent' ? 'error' : 'default'} /></Stack>} /></Box>
    {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError('')}>{error}</Alert>}
    <Card className="action-strip"><CardContent><Stack direction={{ xs: 'column', md: 'row' }} alignItems={{ md: 'center' }} justifyContent="space-between" gap={2}><Box><Typography fontWeight={800}>Next action</Typography><Typography variant="body2" color="text.secondary">{nextStep(status)}</Typography></Box><Stack direction="row" gap={1} flexWrap="wrap">
      {status === 'DRAFT' && (isOwner || admin) && <Button variant="contained" startIcon={<SendRounded />} onClick={() => execute('submit')} disabled={action.isPending}>Submit to IT</Button>}
      {status === 'SUBMITTED' && (hasRole('IT Employee') || admin) && <><Button variant="contained" startIcon={<PersonAddAltRounded />} onClick={() => execute('claim')} disabled={action.isPending}>Claim request</Button>{can('requests.assign') && <Button variant="outlined" onClick={() => setDialog('assign')}>Assign</Button>}</>}
      {status === 'UNDER_REVIEW' && (isAssignee || admin) && <Button variant="contained" startIcon={<ApprovalRounded />} onClick={() => setDialog('approval')}>Request approval</Button>}
      {status === 'PENDING_IT_APPROVAL' && (isApprover || admin) && <><Button color="success" variant="contained" startIcon={<CheckCircleRounded />} onClick={() => setDialog('approve')}>Approve</Button><Button color="warning" variant="outlined" startIcon={<HelpRounded />} onClick={() => setDialog('more-information')}>Request information</Button><Button color="error" variant="outlined" startIcon={<CancelRounded />} onClick={() => setDialog('reject')}>Reject</Button></>}
      {status === 'MORE_INFORMATION_REQUIRED' && (isOwner || admin) && <Button variant="contained" startIcon={<SendRounded />} onClick={() => execute('information-supplied')}>Information supplied</Button>}
      {status === 'APPROVED' && can('requests.complete') && <Button variant="contained" startIcon={<PlayArrowRounded />} onClick={() => execute('start')}>Start work</Button>}
      {status === 'IN_PROGRESS' && can('requests.complete') && <Button color="success" variant="contained" startIcon={<TaskAltRounded />} onClick={() => execute('complete')}>Mark completed</Button>}
      {!['REJECTED', 'COMPLETED', 'CANCELLED'].includes(status) && (isOwner || admin) && <Button color="inherit" onClick={() => execute('cancel')}>Cancel request</Button>}
    </Stack></Stack></CardContent></Card>

    <Grid container spacing={2} mt={.2}>
      <Grid size={{ xs: 12, lg: 8 }}><Card><Tabs value={tab} onChange={(_, value) => setTab(value)} variant="scrollable"><Tab icon={<ChatBubbleOutlineRounded />} iconPosition="start" label="Conversation" /><Tab icon={<HistoryRounded />} iconPosition="start" label="Activity" /><Tab icon={<ApprovalRounded />} iconPosition="start" label="Approvals" /></Tabs><Divider />
        <CardContent>
          {tab === 0 && <Stack gap={2.5}>
            <Box className="composer"><TextField fullWidth multiline minRows={3} placeholder="Add an update or reply…" value={commentText} onChange={e => setCommentText(e.target.value)} /><Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ sm: 'center' }} gap={1} mt={1.5}>{can('requests.internal-note') ? <FormControlLabel control={<Switch checked={internal} onChange={e => setInternal(e.target.checked)} />} label="Internal note" /> : <span />}<Button variant="contained" startIcon={<SendRounded />} disabled={!commentText.trim() || addComment.isPending} onClick={() => addComment.mutate()}>Add comment</Button></Stack></Box>
            {comments.data?.length ? comments.data.map(entry => <Box key={entry.id} className="comment"><Avatar>{entry.authorName.split(' ').map(x => x[0]).slice(0, 2).join('')}</Avatar><Box flex={1}><Stack direction="row" justifyContent="space-between" gap={2}><Box><Typography fontWeight={800}>{entry.authorName}</Typography><Typography variant="caption" color="text.secondary">{dateTime(entry.createdAt)}</Typography></Box>{(entry.visibility === 1 || entry.visibility === 'Internal') && <Chip size="small" label="Internal" color="warning" variant="outlined" />}</Stack><Typography dir="auto" mt={1.2} whiteSpace="pre-wrap">{entry.body}</Typography></Box></Box>) : <Typography color="text.secondary" textAlign="center" py={4}>No comments yet. Start the conversation above.</Typography>}
          </Stack>}
          {tab === 1 && (timeline.isLoading ? <Loading /> : <List>{timeline.data?.map(entry => <ListItem key={entry.id} alignItems="flex-start"><ListItemAvatar><Avatar sx={{ bgcolor: 'primary.light', color: 'primary.dark' }}><HistoryRounded fontSize="small" /></Avatar></ListItemAvatar><ListItemText primary={entry.description} secondary={`${entry.actorName} · ${dateTime(entry.createdAt)}`} /></ListItem>)}</List>)}
          {tab === 2 && <Stack gap={2}>{item.approvals.length ? item.approvals.map(approval => <Paper key={approval.id} variant="outlined" sx={{ p: 2 }}><Stack direction="row" justifyContent="space-between"><Box><Typography fontWeight={800}>{approval.approverName}</Typography><Typography variant="body2" color="text.secondary">Requested {dateTime(approval.requestedAt)}</Typography></Box><Chip label={decisionLabel(approval.decision)} color={decisionColor(approval.decision)} /></Stack>{approval.comment && <Typography mt={1.5}>{approval.comment}</Typography>}</Paper>) : <Typography color="text.secondary" textAlign="center" py={4}>No approval has been requested yet.</Typography>}</Stack>}
        </CardContent>
      </Card></Grid>
      <Grid size={{ xs: 12, lg: 4 }}><Stack gap={2}>
        <Card><CardContent><Typography variant="h3" mb={2}>Ticket details</Typography><Detail label="Vendor" value={request.vendorName} /><Detail label="Amount" value={money(request.amount, request.currency)} /><Detail label="WCF number" value={request.wcfNumber} /><Detail label="Invoice number" value={request.invoiceNumber} /><Detail label="Purchase order" value={item.purchaseOrderNumber} /><Detail label="Due date" value={`${dateOnly(request.dueAt)}${request.isOverdue ? ' · Overdue' : ''}`} alert={request.isOverdue} /><Divider sx={{ my: 2 }} /><Typography variant="body2" color="text.secondary">Description</Typography><Typography dir="auto" mt={.6} whiteSpace="pre-wrap">{item.description}</Typography></CardContent></Card>
        <Card><CardContent><Typography variant="h3" mb={2}>Ownership</Typography><Detail label="Current assignee" value={item.assignedEmployeeName ?? 'Unassigned'} /><Detail label="Required approver" value={item.requiredApproverName ?? 'Not selected'} /><Detail label="Assigned department" value={request.assignedDepartment.name} /></CardContent></Card>
        <Card><CardContent><Stack direction="row" justifyContent="space-between" alignItems="center" mb={1.5}><Box><Typography variant="h3">Attachments</Typography><Typography variant="caption" color="text.secondary">PDF, images, DOCX or XLSX · 20 MB max</Typography></Box><Tooltip title="Upload attachment"><IconButton onClick={() => fileRef.current?.click()}><UploadFileRounded /></IconButton></Tooltip></Stack><input hidden type="file" ref={fileRef} accept=".pdf,.png,.jpg,.jpeg,.docx,.xlsx" onChange={e => upload(e.target.files?.[0])} />
          {item.attachments.length ? <List disablePadding>{item.attachments.map(file => <ListItem key={file.id} disableGutters secondaryAction={<IconButton component="a" href={`/api/v1/requests/${id}/attachments/${file.id}`}><DownloadRounded /></IconButton>}><ListItemAvatar><Avatar variant="rounded" sx={{ bgcolor: 'primary.light', color: 'primary.dark' }}><AttachFileRounded /></Avatar></ListItemAvatar><ListItemText primary={file.originalFileName} secondary={`${formatBytes(file.size)} · ${file.uploaderName}`} /></ListItem>)}</List> : <Typography variant="body2" color="text.secondary">No files uploaded.</Typography>}
        </CardContent></Card>
      </Stack></Grid>
    </Grid>

    <Dialog open={dialog !== null} onClose={() => setDialog(null)} fullWidth maxWidth="sm"><DialogTitle>{dialogTitle(dialog)}</DialogTitle><DialogContent><Stack gap={2} pt={1}>
      {(dialog === 'approval' || dialog === 'assign') && <TextField select label={dialog === 'approval' ? 'IT Manager' : 'IT Employee'} value={selectedUser} onChange={e => setSelectedUser(e.target.value)} fullWidth>{(dialog === 'approval' ? lookups.data?.itManagers : lookups.data?.itEmployees)?.map(person => <MenuItem key={person.id} value={person.id}>{person.displayName} · {person.email}</MenuItem>)}</TextField>}
      {dialog !== 'assign' && <TextField multiline minRows={3} label={dialog === 'approval' || dialog === 'approve' ? 'Comment (optional)' : 'Comment (required)'} value={comment} onChange={e => setComment(e.target.value)} fullWidth />}
    </Stack></DialogContent><DialogActions><Button onClick={() => setDialog(null)}>Cancel</Button><Button variant="contained" color={dialog === 'reject' ? 'error' : dialog === 'approve' ? 'success' : 'primary'} disabled={action.isPending || ((dialog === 'approval' || dialog === 'assign') && !selectedUser) || ((dialog === 'reject' || dialog === 'more-information') && !comment.trim())} onClick={() => {
      if (dialog === 'approval') action.mutate({ path: 'request-approval', body: { approverUserId: selectedUser, comment, version: request.version } })
      else if (dialog === 'assign') action.mutate({ path: 'assign', body: { userId: selectedUser, reason: 'Assigned from request page', version: request.version } })
      else action.mutate({ path: `approvals/${dialog}`, body: { comment, version: request.version } })
    }}>Confirm</Button></DialogActions></Dialog>
  </Box>
}

function Detail({ label, value, alert }: { label: string; value?: string; alert?: boolean }) { return <Stack direction="row" justifyContent="space-between" gap={2} py={.85}><Typography variant="body2" color="text.secondary">{label}</Typography><Typography variant="body2" fontWeight={700} textAlign="right" color={alert ? 'error.main' : 'text.primary'}>{value || '—'}</Typography></Stack> }
function nextStep(status: string) { return ({ DRAFT: 'Review the details and supporting documents, then submit to IT.', SUBMITTED: 'An IT employee needs to claim or receive this request.', UNDER_REVIEW: 'IT is reviewing the request before manager approval.', PENDING_IT_APPROVAL: 'The selected IT Manager must make a decision.', MORE_INFORMATION_REQUIRED: 'Purchasing needs to add the requested information.', APPROVED: 'IT can now begin the approved work.', IN_PROGRESS: 'Work is underway and can be marked completed.', COMPLETED: 'This request is complete and retained for audit.', REJECTED: 'The manager rejected this request.', CANCELLED: 'This request was cancelled.' } as Record<string, string>)[status] ?? 'Review the request history.' }
function dialogTitle(dialog: string | null) { return ({ approval: 'Request IT Manager approval', approve: 'Approve request', reject: 'Reject request', 'more-information': 'Request more information', assign: 'Assign IT employee' } as Record<string, string>)[dialog ?? ''] ?? '' }
function decisionLabel(value: number | string) { return typeof value === 'number' ? ['Pending', 'Approved', 'Rejected', 'More information'][value] : value }
function decisionColor(value: number | string): 'default' | 'success' | 'error' | 'warning' { const label = decisionLabel(value); return label === 'Approved' ? 'success' : label === 'Rejected' ? 'error' : label.includes('Information') || label.includes('information') ? 'warning' : 'default' }
function formatBytes(value: number) { return value < 1024 * 1024 ? `${Math.ceil(value / 1024)} KB` : `${(value / 1024 / 1024).toFixed(1)} MB` }
