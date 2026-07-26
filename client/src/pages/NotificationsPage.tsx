import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router-dom'
import { Avatar, Box, Button, Card, List, ListItemButton, ListItemAvatar, ListItemText, Stack, Typography } from '@mui/material'
import NotificationsRounded from '@mui/icons-material/NotificationsRounded'
import DoneAllRounded from '@mui/icons-material/DoneAllRounded'
import { api, post } from '../api'
import { EmptyState, ErrorState, Loading, PageHeader, dateTime } from '../components/common'
import type { PageResult } from '../types'
import { useLanguage } from '../i18n'

type Notification = { id: string; requestId?: string; type: string; title: string; body: string; createdAt: string; readAt?: string }

export default function NotificationsPage({ onRead }: { onRead: () => void }) {
  const navigate = useNavigate()
  const { t } = useLanguage()
  const client = useQueryClient()
  const query = useQuery({ queryKey: ['notifications'], queryFn: () => api<PageResult<Notification>>('/api/v1/notifications?page=1&pageSize=100') })
  const markAll = async () => { await post('/api/v1/notifications/read-all'); await client.invalidateQueries({ queryKey: ['notifications'] }); onRead() }
  const open = async (note: Notification) => { if (!note.readAt) await post(`/api/v1/notifications/${note.id}/read`); onRead(); if (note.requestId) navigate(`/requests/${note.requestId}`); else query.refetch() }
  return <>
    <PageHeader eyebrow={t('projectName')} title={t('notifications')} description={t('notificationDescription')} action={<Button startIcon={<DoneAllRounded />} onClick={markAll}>{t('markAllRead')}</Button>} />
    <Card>{query.isLoading ? <Loading /> : query.error ? <Box p={3}><ErrorState error={query.error} retry={() => query.refetch()} /></Box> : query.data!.items.length ? <List disablePadding>{query.data!.items.map(note => <ListItemButton key={note.id} onClick={() => open(note)} divider sx={{ py: 2, bgcolor: note.readAt ? 'transparent' : 'primary.light', '&:hover': { bgcolor: note.readAt ? 'action.hover' : '#cde7e9' } }}><ListItemAvatar><Avatar sx={{ bgcolor: note.readAt ? 'grey.200' : 'primary.main', color: note.readAt ? 'text.secondary' : 'white' }}><NotificationsRounded /></Avatar></ListItemAvatar><ListItemText primary={<Stack direction="row" justifyContent="space-between" gap={2}><Typography fontWeight={note.readAt ? 600 : 850}>{note.title}</Typography><Typography variant="caption" color="text.secondary">{dateTime(note.createdAt)}</Typography></Stack>} secondary={note.body} /></ListItemButton>)}</List> : <EmptyState title="You’re all caught up" message="New assignments and approval activity will appear here." />}</Card>
  </>
}
