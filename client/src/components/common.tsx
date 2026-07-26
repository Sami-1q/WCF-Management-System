import { Alert, Box, Button, Chip, CircularProgress, Stack, Typography } from '@mui/material'
import type { ReactNode } from 'react'
import type { Status } from '../types'

export function PageHeader({ eyebrow, title, description, action }: { eyebrow?: string; title: string; description?: string; action?: ReactNode }) {
  return <Stack className="page-header" direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ sm: 'flex-end' }} gap={2} mb={3}>
    <Box>
      {eyebrow && <Typography variant="overline" color="primary.main" fontWeight={800} letterSpacing=".09em">{eyebrow}</Typography>}
      <Typography variant="h1">{title}</Typography>
      {description && <Typography color="text.secondary" mt={.7} maxWidth={760}>{description}</Typography>}
    </Box>
    {action}
  </Stack>
}

export function StatusChip({ status }: { status: Status }) {
  return <Chip className="status-chip" size="small" label={status.label} sx={{ bgcolor: `${status.color}18`, color: status.color, border: `1px solid ${status.color}38` }} />
}

export function Loading({ label = 'Loading…' }: { label?: string }) {
  return <Stack minHeight={260} alignItems="center" justifyContent="center" gap={2}><CircularProgress size={32} /><Typography color="text.secondary">{label}</Typography></Stack>
}

export function ErrorState({ error, retry }: { error: unknown; retry?: () => void }) {
  return <Alert severity="error" action={retry && <Button color="inherit" onClick={retry}>Try again</Button>}>
    {error instanceof Error ? error.message : 'Something went wrong.'}
  </Alert>
}

export function EmptyState({ title, message, action }: { title: string; message: string; action?: ReactNode }) {
  return <Box className="empty-state"><Box className="empty-mark">✓</Box><Typography variant="h3">{title}</Typography><Typography color="text.secondary">{message}</Typography>{action}</Box>
}

export const money = (amount: number, currency: string) => new Intl.NumberFormat('en', { style: 'currency', currency }).format(amount)
export const dateTime = (value?: string) => value ? new Intl.DateTimeFormat('en', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Riyadh' }).format(new Date(value)) : '—'
export const dateOnly = (value?: string) => value ? new Intl.DateTimeFormat('en', { dateStyle: 'medium', timeZone: 'Asia/Riyadh' }).format(new Date(value)) : '—'
