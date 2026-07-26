import { render, screen } from '@testing-library/react'
import { ThemeProvider } from '@mui/material'
import { describe, expect, it } from 'vitest'
import { PageHeader, StatusChip, money } from './common'
import { theme } from '../theme'

describe('shared presentation components', () => {
  it('renders the page heading and supporting text', () => {
    render(<ThemeProvider theme={theme}><PageHeader eyebrow="Overview" title="Requests" description="Track every approval" /></ThemeProvider>)
    expect(screen.getByRole('heading', { name: 'Requests' })).toBeInTheDocument()
    expect(screen.getByText('Track every approval')).toBeInTheDocument()
  })

  it('renders configurable status presentation', () => {
    render(<ThemeProvider theme={theme}><StatusChip status={{ id: '1', code: 'APPROVED', label: 'Approved', color: '#059669' }} /></ThemeProvider>)
    expect(screen.getByText('Approved')).toBeInTheDocument()
  })

  it('formats monetary values with their ISO currency', () => {
    expect(money(1250.5, 'SAR')).toContain('1,250.50')
  })
})
