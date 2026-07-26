import { useState } from 'react'
import { Alert, Box, Button, Card, Checkbox, Divider, FormControlLabel, Stack, TextField, Typography } from '@mui/material'
import LockRounded from '@mui/icons-material/LockRounded'
import Microsoft from '@mui/icons-material/WindowRounded'
import TranslateRounded from '@mui/icons-material/TranslateRounded'
import { useAuth } from '../auth'
import { useLanguage } from '../i18n'

export default function LoginPage() {
  const { login, entraEnabled, entraOnlyEmployees } = useAuth()
  const { t, toggleLanguage } = useLanguage()
  const [identifier, setIdentifier] = useState('admin')
  const [password, setPassword] = useState('')
  const [rememberMe, setRememberMe] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState(() => new URLSearchParams(window.location.search).get('entraError') ?? '')

  const submit = async (event: React.FormEvent) => {
    event.preventDefault(); setBusy(true); setError('')
    try { await login(identifier, password, rememberMe) }
    catch (err) { setError(err instanceof Error ? err.message : 'Sign-in failed.') }
    finally { setBusy(false) }
  }

  return <Box className="login-shell">
    <Box className="login-brand-panel">
      <Box className="brand-lockup"><Box className="brand-mark" aria-hidden="true">WF</Box><Box><Typography fontWeight={800}>Workflow Service Desk</Typography><Typography variant="caption" sx={{ opacity: .72 }}>WCF & invoice approvals</Typography></Box></Box>
      <Box maxWidth={520}>
        <Typography className="login-kicker">{t('clearerPath')}</Typography>
        <Typography variant="h1" fontSize={{ xs: '2.4rem', md: '4rem' }} color="white" lineHeight={1.02}>{t('heroLineOne')}<br />{t('heroLineTwo')}</Typography>
        <Typography mt={2.5} fontSize="1.08rem" sx={{ color: 'rgba(255,255,255,.72)' }}>{t('heroDescription')}</Typography>
      </Box>
      <Typography variant="caption" sx={{ color: 'rgba(255,255,255,.55)' }}>Secure internal workflow service</Typography>
    </Box>
    <Box className="login-form-panel">
      <Card component="form" onSubmit={submit} className="login-card">
        <Button size="small" startIcon={<TranslateRounded />} onClick={toggleLanguage} sx={{ alignSelf: 'flex-end' }}>{t('switchLanguage')}</Button>
        <Box className="login-icon"><LockRounded /></Box>
        <Typography variant="h2" mt={2}>{t('welcomeBack')}</Typography>
        <Typography color="text.secondary" mb={3}>{t('employeeMicrosoft')}</Typography>
        {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
        <Stack gap={2}>
          {entraEnabled
            ? <Button component="a" href="/api/v1/auth/entra" variant="contained" size="large" startIcon={<Microsoft />}>{t('continueMicrosoft')}</Button>
            : entraOnlyEmployees && <Alert severity="warning">{t('entraMissing')}</Alert>}
          <Divider>{t('emergencyAdmin')}</Divider>
          <TextField label={t('adminUsername')} value={identifier} onChange={event => setIdentifier(event.target.value)} helperText={t('adminHelper')} autoComplete="username" required fullWidth />
          <TextField label={t('adminPassword')} value={password} onChange={event => setPassword(event.target.value)} type="password" autoComplete="current-password" required fullWidth />
          <FormControlLabel control={<Checkbox checked={rememberMe} onChange={event => setRememberMe(event.target.checked)} />} label={t('keepAdminSignedIn')} />
          <Button type="submit" variant="outlined" size="large" disabled={busy}>{busy ? t('signingIn') : t('emergencySignIn')}</Button>
        </Stack>
        <Typography variant="caption" color="text.secondary" display="block" mt={3}>{t('entraManaged')}</Typography>
      </Card>
    </Box>
  </Box>
}
