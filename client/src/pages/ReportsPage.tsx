import { useQuery } from '@tanstack/react-query'
import { Box, Button, Card, CardContent, Grid, Stack, Typography } from '@mui/material'
import DownloadRounded from '@mui/icons-material/DownloadRounded'
import AccessTimeRounded from '@mui/icons-material/AccessTimeRounded'
import WarningAmberRounded from '@mui/icons-material/WarningAmberRounded'
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../api'
import { useAuth } from '../auth'
import { useLanguage } from '../i18n'
import { ErrorState, Loading, PageHeader } from '../components/common'

type Reports = { monthlyVolume: { label: string; count: number }[]; averageApprovalHours: number; decisions: { decision: string; count: number }[]; overdue: number }

export default function ReportsPage() {
  const { can, hasRole } = useAuth()
  const { t } = useLanguage()
  const query = useQuery({ queryKey: ['reports'], queryFn: () => api<Reports>('/api/v1/reports/summary') })
  if (query.isLoading) return <Loading label="Preparing reports…" />
  if (query.error) return <ErrorState error={query.error} retry={() => query.refetch()} />
  const data = query.data!
  const approved = data.decisions.find(x => String(x.decision) === 'Approved' || x.decision === '1')?.count ?? 0
  const rejected = data.decisions.find(x => String(x.decision) === 'Rejected' || x.decision === '2')?.count ?? 0
  const exportAllowed = can('reports.export') || hasRole('System Administrator')
  return <>
    <Box className="report-brand"><Box className="report-brand-mark" aria-hidden="true">WF</Box><Box><Typography variant="overline">Workflow Service Desk</Typography><Typography variant="body2">Controlled WCF and invoice reporting</Typography></Box></Box>
    <PageHeader eyebrow={`${t('projectName')} / ${t('performance')}`} title={t('reports')} description={t('reportsDescription')} action={exportAllowed && <Stack direction="row" gap={1}><Button component="a" href="/api/v1/reports/export?format=csv" variant="outlined" startIcon={<DownloadRounded />}>CSV</Button><Button component="a" href="/api/v1/reports/export?format=xlsx" variant="contained" startIcon={<DownloadRounded />}>Excel</Button></Stack>} />
    <Grid container spacing={2.5}>
      <Grid size={{ xs: 12, md: 4 }}><Card><CardContent><Stack direction="row" justifyContent="space-between"><Box><Typography color="text.secondary" fontWeight={700}>Average approval time</Typography><Typography fontSize="2rem" fontWeight={850} mt={1}>{data.averageApprovalHours}h</Typography><Typography variant="caption" color="text.secondary">From manager request to decision</Typography></Box><AccessTimeRounded color="primary" /></Stack></CardContent></Card></Grid>
      <Grid size={{ xs: 12, md: 4 }}><Card><CardContent><Typography color="text.secondary" fontWeight={700}>Decisions</Typography><Stack direction="row" gap={3} mt={1}><Box><Typography fontSize="2rem" fontWeight={850} color="success.main">{approved}</Typography><Typography variant="caption">Approved</Typography></Box><Box><Typography fontSize="2rem" fontWeight={850} color="error.main">{rejected}</Typography><Typography variant="caption">Rejected</Typography></Box></Stack></CardContent></Card></Grid>
      <Grid size={{ xs: 12, md: 4 }}><Card><CardContent><Stack direction="row" justifyContent="space-between"><Box><Typography color="text.secondary" fontWeight={700}>Overdue requests</Typography><Typography fontSize="2rem" fontWeight={850} mt={1} color={data.overdue ? 'error.main' : 'text.primary'}>{data.overdue}</Typography><Typography variant="caption" color="text.secondary">Currently past due</Typography></Box><WarningAmberRounded color={data.overdue ? 'error' : 'disabled'} /></Stack></CardContent></Card></Grid>
      <Grid size={{ xs: 12 }}><Card><CardContent><Typography variant="h3">Monthly request volume</Typography><Typography variant="body2" color="text.secondary">Requests created during the last twelve months</Typography><Box height={360} mt={3}><ResponsiveContainer width="100%" height="100%"><BarChart data={data.monthlyVolume}><CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="label" /><YAxis allowDecimals={false} /><Tooltip /><Legend /><Bar dataKey="count" name="Requests" fill="#103a6c" radius={[6, 6, 0, 0]} /></BarChart></ResponsiveContainer></Box></CardContent></Card></Grid>
    </Grid>
  </>
}
