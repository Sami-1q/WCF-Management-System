import { useQuery } from '@tanstack/react-query'
import { useNavigate } from 'react-router-dom'
import { Avatar, Box, Button, Card, CardContent, Chip, Grid, LinearProgress, List, ListItem, ListItemAvatar, ListItemButton, ListItemText, Stack, Typography } from '@mui/material'
import AddRounded from '@mui/icons-material/AddRounded'
import ArrowForwardRounded from '@mui/icons-material/ArrowForwardRounded'
import AssignmentRounded from '@mui/icons-material/AssignmentRounded'
import RateReviewRounded from '@mui/icons-material/RateReviewRounded'
import ApprovalRounded from '@mui/icons-material/ApprovalRounded'
import WarningAmberRounded from '@mui/icons-material/WarningAmberRounded'
import TaskAltRounded from '@mui/icons-material/TaskAltRounded'
import { PieChart, Pie, Cell, ResponsiveContainer, Tooltip as ChartTooltip } from 'recharts'
import { api } from '../api'
import { useAuth } from '../auth'
import { useLanguage } from '../i18n'
import { ErrorState, Loading, PageHeader, dateTime } from '../components/common'

type Dashboard = {
  total: number; new: number; underReview: number; waitingApproval: number; approved: number; rejected: number; completed: number; overdue: number
  byStatus: { code: string; label: string; color: string; count: number }[]
  byDepartment: { id: string; name: string; count: number }[]
  recentActivity: { id: string; requestId: string; description: string; actorName: string; createdAt: string }[]
}

export default function DashboardPage() {
  const { user, can } = useAuth()
  const { t } = useLanguage()
  const navigate = useNavigate()
  const query = useQuery({ queryKey: ['dashboard'], queryFn: () => api<Dashboard>('/api/v1/dashboard') })
  if (query.isLoading) return <Loading label="Loading your dashboard…" />
  if (query.error) return <ErrorState error={query.error} retry={() => query.refetch()} />
  const data = query.data!
  const cards = [
    { label: 'New requests', value: data.new, note: 'Awaiting IT triage', icon: <AssignmentRounded />, color: '#2563eb' },
    { label: 'Under review', value: data.underReview, note: 'Actively being reviewed', icon: <RateReviewRounded />, color: '#7c3aed' },
    { label: 'Waiting approval', value: data.waitingApproval, note: 'Manager decision needed', icon: <ApprovalRounded />, color: '#d97706' },
    { label: 'Overdue', value: data.overdue, note: 'Past the due date', icon: <WarningAmberRounded />, color: '#dc2626' },
  ]
  return <>
    <PageHeader eyebrow={`${t('project')} / ${t('projectName')}`} title={t('yourWork')} description={`${t('welcomeBack')}, ${user!.displayName.split(' ')[0]}. ${t('visibleTeams')}`} action={can('requests.create') && <Button variant="contained" startIcon={<AddRounded />} onClick={() => navigate('/requests/new')}>{t('createTicket')}</Button>} />
    <Grid container spacing={2}>
      {cards.map(card => <Grid key={card.label} size={{ xs: 12, sm: 6, xl: 3 }}><Card className="metric-card"><CardContent><Stack direction="row" justifyContent="space-between"><Box><Typography color="text.secondary" fontWeight={700}>{card.label}</Typography><Typography fontSize="2.15rem" fontWeight={800} mt={.6}>{card.value}</Typography></Box><Avatar sx={{ bgcolor: `${card.color}16`, color: card.color }}>{card.icon}</Avatar></Stack><Typography variant="caption" color="text.secondary">{card.note}</Typography></CardContent></Card></Grid>)}
      <Grid size={{ xs: 12, lg: 7 }}><Card sx={{ height: '100%' }}><CardContent>
        <Stack direction="row" justifyContent="space-between" alignItems="center"><Box><Typography variant="h3">Ticket portfolio</Typography><Typography variant="body2" color="text.secondary">{data.total} tickets across every visible status</Typography></Box><Button size="small" endIcon={<ArrowForwardRounded />} onClick={() => navigate('/requests')}>View tickets</Button></Stack>
        <Box height={285} mt={1}><ResponsiveContainer width="100%" height="100%"><PieChart><Pie data={data.byStatus.filter(x => x.count > 0)} dataKey="count" nameKey="label" innerRadius={65} outerRadius={100} paddingAngle={3}>{data.byStatus.filter(x => x.count > 0).map(x => <Cell key={x.code} fill={x.color} />)}</Pie><ChartTooltip /></PieChart></ResponsiveContainer></Box>
        <Stack direction="row" flexWrap="wrap" gap={1}>{data.byStatus.filter(x => x.count > 0).map(x => <Chip key={x.code} size="small" label={`${x.label} · ${x.count}`} sx={{ bgcolor: `${x.color}12`, color: x.color, fontWeight: 700 }} />)}</Stack>
      </CardContent></Card></Grid>
      <Grid size={{ xs: 12, lg: 5 }}><Card sx={{ height: '100%' }}><CardContent>
        <Typography variant="h3">Departments</Typography><Typography variant="body2" color="text.secondary" mb={2.5}>Visible request volume by requesting department</Typography>
        <Stack gap={2.2}>{data.byDepartment.length ? data.byDepartment.map(item => <Box key={item.id}><Stack direction="row" justifyContent="space-between" mb={.8}><Typography variant="body2" fontWeight={700}>{item.name}</Typography><Typography variant="body2" color="text.secondary">{item.count}</Typography></Stack><LinearProgress variant="determinate" value={data.total ? item.count / data.total * 100 : 0} sx={{ height: 8, borderRadius: 5 }} /></Box>) : <Typography color="text.secondary">No department data yet.</Typography>}</Stack>
      </CardContent></Card></Grid>
      <Grid size={{ xs: 12 }}><Card><CardContent>
        <Stack direction="row" justifyContent="space-between" alignItems="center"><Box><Typography variant="h3">Recent activity</Typography><Typography variant="body2" color="text.secondary">The latest events across requests you can see</Typography></Box><TaskAltRounded color="primary" /></Stack>
        <List disablePadding sx={{ mt: 1.5 }}>{data.recentActivity.length ? data.recentActivity.map(item => <ListItemButton key={item.id} divider onClick={() => navigate(`/requests/${item.requestId}`)}><ListItemAvatar><Avatar sx={{ bgcolor: 'primary.light', color: 'primary.dark', fontSize: '.8rem' }}>{item.actorName.split(' ').map(x => x[0]).slice(0, 2).join('')}</Avatar></ListItemAvatar><ListItemText primary={item.description} secondary={`${item.actorName} · ${dateTime(item.createdAt)}`} /></ListItemButton>) : <ListItem><ListItemText primary="No activity yet" secondary="New request actions will appear here." /></ListItem>}</List>
      </CardContent></Card></Grid>
    </Grid>
  </>
}
