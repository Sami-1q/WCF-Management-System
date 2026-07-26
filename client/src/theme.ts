import { createTheme, type Direction } from '@mui/material/styles'

export const createAppTheme = (direction: Direction) => createTheme({
  direction,
  palette: {
    mode: 'light',
    primary: { main: '#103a6c', dark: '#082b52', light: '#e9f1f7' },
    secondary: { main: '#22cbd4', dark: '#129aa3', contrastText: '#082b52' },
    background: { default: '#f7f8f9', paper: '#ffffff' },
    text: { primary: '#172b4d', secondary: '#626f86' },
    divider: '#dfe1e6',
  },
  shape: { borderRadius: 6 },
  typography: {
    fontFamily: direction === 'rtl' ? 'Tahoma, Arial, "Segoe UI", sans-serif' : 'Inter, Aptos, "Segoe UI", sans-serif',
    h1: { fontSize: '1.65rem', fontWeight: 650, letterSpacing: '-0.025em' },
    h2: { fontSize: '1.35rem', fontWeight: 650, letterSpacing: '-0.02em' },
    h3: { fontSize: '1rem', fontWeight: 650 },
    body2: { fontSize: '.875rem' },
    button: { textTransform: 'none', fontWeight: 600 },
  },
  components: {
    MuiButton: { styleOverrides: { root: { borderRadius: 4, boxShadow: 'none' } } },
    MuiCard: { styleOverrides: { root: { border: '1px solid #dfe1e6', boxShadow: 'none' } } },
    MuiChip: { styleOverrides: { root: { borderRadius: 4, fontWeight: 600 } } },
    MuiTableCell: { styleOverrides: { head: { color: '#40566f', fontWeight: 650, background: '#f7f9fb' } } },
    MuiAppBar: { styleOverrides: { root: { backgroundImage: 'none' } } },
    MuiTextField: { defaultProps: { size: 'small' } },
    MuiSelect: { defaultProps: { size: 'small' } },
  },
})

// Stable left-to-right theme retained for isolated component tests.
export const theme = createAppTheme('ltr')
