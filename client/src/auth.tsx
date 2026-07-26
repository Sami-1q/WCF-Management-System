import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, ensureCsrf, post, resetCsrf } from './api'
import type { User } from './types'

type AuthValue = {
  user: User | null
  loading: boolean
  entraEnabled: boolean
  entraOnlyEmployees: boolean
  login: (identifier: string, password: string, rememberMe?: boolean) => Promise<void>
  logout: () => Promise<void>
  refresh: () => Promise<void>
  can: (permission: string) => boolean
  hasRole: (role: string) => boolean
}

const AuthContext = createContext<AuthValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null)
  const [loading, setLoading] = useState(true)
  const [entraEnabled, setEntraEnabled] = useState(false)
  const [entraOnlyEmployees, setEntraOnlyEmployees] = useState(true)

  const refresh = async () => {
    try { setUser(await api<User>('/api/v1/auth/me')) }
    catch { setUser(null) }
  }

  useEffect(() => {
    Promise.all([
      api<{ entraEnabled: boolean; entraOnlyEmployees: boolean }>('/api/v1/auth/status').then(x => {
        setEntraEnabled(x.entraEnabled)
        setEntraOnlyEmployees(x.entraOnlyEmployees)
      }),
      refresh(),
    ]).finally(() => setLoading(false))
  }, [])

  const value = useMemo<AuthValue>(() => ({
    user,
    loading,
    entraEnabled,
    entraOnlyEmployees,
    login: async (identifier, password, rememberMe = false) => { await post('/api/v1/auth/login', { identifier, password, rememberMe }); resetCsrf(); await ensureCsrf(); await refresh() },
    logout: async () => { await post('/api/v1/auth/logout'); resetCsrf(); setUser(null) },
    refresh,
    can: permission => user?.permissions.includes(permission) ?? false,
    hasRole: role => user?.roles.includes(role) ?? false,
  }), [user, loading, entraEnabled, entraOnlyEmployees])

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const value = useContext(AuthContext)
  if (!value) throw new Error('AuthProvider is missing')
  return value
}
