import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { HubConnectionBuilder } from '@microsoft/signalr'
import { AppBar, Avatar, Badge, Box, Button, Divider, Drawer, IconButton, List, ListItemButton, ListItemIcon, ListItemText, Menu, MenuItem, Snackbar, Stack, Toolbar, Tooltip, Typography, useMediaQuery, useTheme } from '@mui/material'
import DashboardRounded from '@mui/icons-material/DashboardRounded'
import ConfirmationNumberRounded from '@mui/icons-material/ConfirmationNumberRounded'
import ViewKanbanRounded from '@mui/icons-material/ViewKanbanRounded'
import AddCircleOutlineRounded from '@mui/icons-material/AddCircleOutlineRounded'
import NotificationsRounded from '@mui/icons-material/NotificationsRounded'
import BarChartRounded from '@mui/icons-material/BarChartRounded'
import AdminPanelSettingsRounded from '@mui/icons-material/AdminPanelSettingsRounded'
import MenuRounded from '@mui/icons-material/MenuRounded'
import LogoutRounded from '@mui/icons-material/LogoutRounded'
import TranslateRounded from '@mui/icons-material/TranslateRounded'
import { useAuth } from './auth'
import { useLanguage } from './i18n'
import { api } from './api'
import { Loading } from './components/common'
import LoginPage from './pages/LoginPage'

const DashboardPage = lazy(() => import('./pages/DashboardPage'))
const RequestsPage = lazy(() => import('./pages/RequestsPage'))
const BoardPage = lazy(() => import('./pages/BoardPage'))
const CreateRequestPage = lazy(() => import('./pages/CreateRequestPage'))
const RequestDetailPage = lazy(() => import('./pages/RequestDetailPage'))
const NotificationsPage = lazy(() => import('./pages/NotificationsPage'))
const ReportsPage = lazy(() => import('./pages/ReportsPage'))
const AdminPage = lazy(() => import('./pages/AdminPage'))

const drawerWidth = 240

export default function App() {
  const { user, loading } = useAuth()
  if (loading) return <Loading label="Preparing your workspace…" />
  if (!user) return <LoginPage />
  return <Workspace />
}

function Workspace() {
  const { user, logout, can, hasRole } = useAuth()
  const { direction, t, toggleLanguage } = useLanguage()
  const theme = useTheme()
  const mobile = useMediaQuery(theme.breakpoints.down('md'))
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [anchor, setAnchor] = useState<HTMLElement | null>(null)
  const [unread, setUnread] = useState(0)
  const [toast, setToast] = useState('')
  const navigate = useNavigate()
  const location = useLocation()

  const refreshUnread = () => api<{ count: number }>('/api/v1/notifications/unread-count').then(x => setUnread(x.count)).catch(() => undefined)
  useEffect(() => {
    refreshUnread()
    const connection = new HubConnectionBuilder().withUrl('/hubs/notifications').withAutomaticReconnect().build()
    connection.on('notification', (note: { title: string }) => { setToast(note.title); refreshUnread() })
    connection.start().catch(() => undefined)
    return () => { void connection.stop() }
  }, [])

  const nav = useMemo(() => [
    { label: t('dashboard'), path: '/', icon: <DashboardRounded /> },
    { label: t('board'), path: '/board', icon: <ViewKanbanRounded /> },
    { label: t('tickets'), path: '/requests', icon: <ConfirmationNumberRounded /> },
    ...(can('requests.create') ? [{ label: t('createTicket'), path: '/requests/new', icon: <AddCircleOutlineRounded /> }] : []),
    { label: t('notifications'), path: '/notifications', icon: <NotificationsRounded />, badge: unread },
    ...(can('reports.view') ? [{ label: t('reports'), path: '/reports', icon: <BarChartRounded /> }] : []),
    ...(hasRole('System Administrator') || can('audit.view') ? [{ label: t('administration'), path: '/admin', icon: <AdminPanelSettingsRounded /> }] : []),
  ], [can, hasRole, unread, t])

  const drawer = <Box className="nav-panel">
    <Toolbar />
    <Box className="project-switcher"><Box className="project-avatar" aria-hidden="true">WF</Box><Box minWidth={0}><Typography variant="body2" fontWeight={700} noWrap>{t('projectName')}</Typography><Typography variant="caption" color="text.secondary">{t('projectDescription')}</Typography></Box></Box>
    <Box px={2.25} pt={1.5}><Typography className="nav-section-label" variant="overline">{t('project')}</Typography></Box>
    <List sx={{ px: 1.5 }}>
      {nav.map(item => <ListItemButton key={item.path} selected={location.pathname === item.path || (item.path === '/requests' && location.pathname.startsWith('/requests/') && location.pathname !== '/requests/new')} onClick={() => { navigate(item.path); setDrawerOpen(false) }}>
        <ListItemIcon>{item.badge ? <Badge badgeContent={item.badge} color="secondary">{item.icon}</Badge> : item.icon}</ListItemIcon><ListItemText primary={item.label} />
      </ListItemButton>)}
    </List>
    <Box mt="auto" px={2.25} py={2}><Typography variant="caption" color="text.secondary">{t('serviceFooter')}</Typography><Typography variant="caption" color="text.secondary" display="block">{t('controlledAudit')}</Typography></Box>
  </Box>

  return <Box display="flex" minHeight="100vh">
    <AppBar position="fixed" elevation={0} className="global-bar">
      <Toolbar className="global-toolbar">
        {mobile && <IconButton color="inherit" onClick={() => setDrawerOpen(true)} edge="start"><MenuRounded /></IconButton>}
        <Stack direction="row" alignItems="center" gap={1.1}><Box className="topbar-mark" aria-hidden="true">WF</Box><Typography fontWeight={750} color="inherit">Workflow Desk</Typography></Stack>
        {can('requests.create') && <Button className="topbar-create" variant="contained" startIcon={<AddCircleOutlineRounded />} onClick={() => navigate('/requests/new')}>{t('createTicket')}</Button>}
        <Box flex={1} />
        <Tooltip title={t('switchLanguage')}><IconButton color="inherit" onClick={toggleLanguage}><TranslateRounded /></IconButton></Tooltip>
        <Tooltip title={t('notifications')}><IconButton color="inherit" onClick={() => navigate('/notifications')}><Badge badgeContent={unread} color="secondary"><NotificationsRounded /></Badge></IconButton></Tooltip>
        <Divider orientation="vertical" flexItem sx={{ mx: 1.5, my: 1.4, borderColor: 'rgba(255,255,255,.35)' }} />
        <Stack direction="row" alignItems="center" gap={1.25} onClick={e => setAnchor(e.currentTarget)} sx={{ cursor: 'pointer' }}>
          <Avatar sx={{ bgcolor: 'white', color: 'primary.dark', width: 32, height: 32, fontSize: '.78rem', fontWeight: 800 }}>{user!.displayName.split(' ').map(x => x[0]).slice(0, 2).join('')}</Avatar>
          <Box display={{ xs: 'none', sm: 'block' }}><Typography variant="body2" color="inherit" fontWeight={700}>{user!.displayName}</Typography><Typography variant="caption" sx={{ color: 'rgba(255,255,255,.72)' }}>{user!.roles[0]}</Typography></Box>
        </Stack>
        <Menu anchorEl={anchor} open={Boolean(anchor)} onClose={() => setAnchor(null)}><MenuItem onClick={() => { setAnchor(null); logout() }}><ListItemIcon><LogoutRounded fontSize="small" /></ListItemIcon>{t('signOut')}</MenuItem></Menu>
      </Toolbar>
    </AppBar>
    <Box component="nav" sx={{ width: { md: drawerWidth }, flexShrink: { md: 0 } }}>
      <Drawer anchor={direction === 'rtl' ? 'right' : 'left'} variant={mobile ? 'temporary' : 'permanent'} open={mobile ? drawerOpen : true} onClose={() => setDrawerOpen(false)} ModalProps={{ keepMounted: true }} sx={{ '& .MuiDrawer-paper': { width: drawerWidth, boxSizing: 'border-box' } }}>{drawer}</Drawer>
    </Box>
    <Box component="main" sx={{ flexGrow: 1, width: { md: `calc(100% - ${drawerWidth}px)` }, pt: '56px' }}><Box className="page-container">
      <Suspense fallback={<Loading label="Opening workspace…" />}><Routes>
        <Route path="/" element={<DashboardPage />} />
        <Route path="/board" element={<BoardPage />} />
        <Route path="/requests" element={<RequestsPage />} />
        <Route path="/requests/new" element={can('requests.create') ? <CreateRequestPage /> : <Navigate to="/requests" replace />} />
        <Route path="/requests/:id" element={<RequestDetailPage />} />
        <Route path="/notifications" element={<NotificationsPage onRead={refreshUnread} />} />
        <Route path="/reports" element={can('reports.view') ? <ReportsPage /> : <Navigate to="/" replace />} />
        <Route path="/admin" element={hasRole('System Administrator') || can('audit.view') ? <AdminPage /> : <Navigate to="/" replace />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes></Suspense>
    </Box></Box>
    <Snackbar open={Boolean(toast)} autoHideDuration={4500} onClose={() => setToast('')} message={toast} />
  </Box>
}
