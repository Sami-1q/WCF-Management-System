import { useEffect, useMemo, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { useNavigate } from 'react-router-dom'
import { Alert, Box, Button, Card, CardContent, Divider, Grid, MenuItem, Stack, TextField, Typography } from '@mui/material'
import ArrowBackRounded from '@mui/icons-material/ArrowBackRounded'
import SendRounded from '@mui/icons-material/SendRounded'
import SaveRounded from '@mui/icons-material/SaveRounded'
import { api, post } from '../api'
import { useAuth } from '../auth'
import { ErrorState, Loading, PageHeader } from '../components/common'
import type { Lookups, RequestSummary } from '../types'

type FormValues = {
  requestType: number; wcfNumber: string; invoiceNumber: string; vendorName: string; amount: number | ''; currency: string; purchaseOrderNumber: string
  title: string; description: string; requestingDepartmentId: string; priority: number; dueAt: string
}

const draftKey = 'wcf-new-request-draft-v1'
const defaults: FormValues = { requestType: 0, wcfNumber: '', invoiceNumber: '', vendorName: '', amount: '', currency: 'SAR', purchaseOrderNumber: '', title: '', description: '', requestingDepartmentId: '', priority: 1, dueAt: '' }

export default function CreateRequestPage() {
  const navigate = useNavigate()
  const { user } = useAuth()
  const lookupQuery = useQuery({ queryKey: ['lookups'], queryFn: () => api<Lookups>('/api/v1/lookups') })
  const saved = useMemo(() => { try { return { ...defaults, ...JSON.parse(localStorage.getItem(draftKey) ?? '{}') } } catch { return defaults } }, [])
  const { register, handleSubmit, watch, reset, formState: { errors } } = useForm<FormValues>({ defaultValues: saved })
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const type = watch('requestType')
  const values = watch()
  useEffect(() => { const timer = window.setTimeout(() => localStorage.setItem(draftKey, JSON.stringify(values)), 500); return () => window.clearTimeout(timer) }, [values])
  useEffect(() => {
    if (!watch('requestingDepartmentId') && user?.departments[0]) reset({ ...values, requestingDepartmentId: user.departments[0].departmentId })
  }, [user, reset])

  const submit = async (data: FormValues) => {
    setBusy(true); setError('')
    try {
      const result = await post<RequestSummary>('/api/v1/requests', { ...data, amount: Number(data.amount), dueAt: data.dueAt ? new Date(`${data.dueAt}T23:59:59+03:00`).toISOString() : null })
      localStorage.removeItem(draftKey)
      navigate(`/requests/${result.id}`)
    } catch (err) { setError(err instanceof Error ? err.message : 'Unable to create request.') }
    finally { setBusy(false) }
  }

  if (lookupQuery.isLoading) return <Loading />
  if (lookupQuery.error) return <ErrorState error={lookupQuery.error} retry={() => lookupQuery.refetch()} />

  return <>
    <Button startIcon={<ArrowBackRounded />} onClick={() => navigate('/requests')} sx={{ mb: 1 }}>Back to requests</Button>
    <PageHeader eyebrow="Workflow Service Desk / New ticket" title="Create a WCF or invoice request" description="Capture the complete business context before sending the request to IT." />
    {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
    <Box component="form" onSubmit={handleSubmit(submit)}>
      <Grid container spacing={2.5}>
        <Grid size={{ xs: 12, lg: 8 }}><Stack gap={2.5}>
          <Card><CardContent><Section title="Request identity" description="Choose the request type and enter its reference numbers." /><Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 4 }}><TextField select fullWidth label="Request type" {...register('requestType', { valueAsNumber: true })}><MenuItem value={0}>WCF</MenuItem><MenuItem value={1}>Invoice</MenuItem><MenuItem value={2}>WCF + invoice</MenuItem></TextField></Grid>
            {(type === 0 || type === 2) && <Grid size={{ xs: 12, sm: 4 }}><TextField fullWidth label="WCF number" {...register('wcfNumber', { required: 'WCF number is required.' })} error={!!errors.wcfNumber} helperText={errors.wcfNumber?.message} /></Grid>}
            {(type === 1 || type === 2) && <Grid size={{ xs: 12, sm: 4 }}><TextField fullWidth label="Invoice number" {...register('invoiceNumber', { required: 'Invoice number is required.' })} error={!!errors.invoiceNumber} helperText={errors.invoiceNumber?.message} /></Grid>}
          </Grid></CardContent></Card>
          <Card><CardContent><Section title="Invoice and supplier" description="Financial information is stored precisely in the request record." /><Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 8 }}><TextField fullWidth label="Vendor or supplier" {...register('vendorName', { required: 'Vendor is required.', maxLength: 200 })} error={!!errors.vendorName} helperText={errors.vendorName?.message} /></Grid>
            <Grid size={{ xs: 7, sm: 2 }}><TextField fullWidth type="number" label="Amount" slotProps={{ htmlInput: { min: .01, step: .01 } }} {...register('amount', { required: 'Amount is required.', min: { value: .01, message: 'Enter a positive amount.' } })} error={!!errors.amount} helperText={errors.amount?.message} /></Grid>
            <Grid size={{ xs: 5, sm: 2 }}><TextField fullWidth label="Currency" {...register('currency', { required: true, minLength: 3, maxLength: 3 })} /></Grid>
            <Grid size={{ xs: 12, sm: 6 }}><TextField fullWidth label="Purchase order number (optional)" {...register('purchaseOrderNumber')} /></Grid>
          </Grid></CardContent></Card>
          <Card><CardContent><Section title="Business context" description="Explain what needs approval and include enough detail for the manager to decide." /><Stack gap={2}>
            <TextField fullWidth label="Request title" {...register('title', { required: 'Title is required.', maxLength: 200 })} error={!!errors.title} helperText={errors.title?.message} />
            <TextField fullWidth multiline minRows={5} label="Description" {...register('description', { required: 'Description is required.', maxLength: 8000 })} error={!!errors.description} helperText={errors.description?.message ?? 'Supporting files can be uploaded after the draft is created.'} />
          </Stack></CardContent></Card>
        </Stack></Grid>
        <Grid size={{ xs: 12, lg: 4 }}><Card className="sticky-card"><CardContent><Section title="Routing and timing" description="The request will be assigned to IT when submitted." /><Stack gap={2}>
          <TextField select fullWidth label="Requesting department" {...register('requestingDepartmentId', { required: true })}>{lookupQuery.data!.departments.filter(d => user?.departments.some(ud => ud.departmentId === d.id) || user?.roles.includes('System Administrator')).map(x => <MenuItem key={x.id} value={x.id}>{x.name}</MenuItem>)}</TextField>
          <TextField select fullWidth label="Priority" {...register('priority', { valueAsNumber: true })}><MenuItem value={0}>Low</MenuItem><MenuItem value={1}>Normal</MenuItem><MenuItem value={2}>High</MenuItem><MenuItem value={3}>Urgent</MenuItem></TextField>
          <TextField fullWidth type="date" label="Due date" slotProps={{ inputLabel: { shrink: true } }} {...register('dueAt')} />
          <Divider />
          <Alert severity="info">Creating this record saves it as a private draft. You can add attachments and submit it from the request page.</Alert>
          <Button type="submit" variant="contained" size="large" startIcon={<SaveRounded />} disabled={busy}>{busy ? 'Creating…' : 'Create draft'}</Button>
          <Button variant="text" startIcon={<SendRounded />} disabled>Submission follows draft review</Button>
        </Stack></CardContent></Card></Grid>
      </Grid>
    </Box>
  </>
}

function Section({ title, description }: { title: string; description: string }) { return <Box mb={2.5}><Typography variant="h3">{title}</Typography><Typography variant="body2" color="text.secondary" mt={.4}>{description}</Typography></Box> }
