import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'

export type Language = 'en' | 'ar'

const messages: Record<Language, Record<string, string>> = {
  en: {
    dashboard: 'Dashboard',
    board: 'Board',
    tickets: 'Tickets',
    createTicket: 'Create ticket',
    notifications: 'Notifications',
    reports: 'Reports',
    administration: 'Administration',
    project: 'Project',
    projectName: 'Workflow Service Desk',
    projectDescription: 'WCF & invoice approvals',
    serviceFooter: 'Internal workflow project',
    controlledAudit: 'Controlled approvals & audit',
    signOut: 'Sign out',
    switchLanguage: 'العربية',
    employeeMicrosoft: 'Employees use Microsoft with company MFA. The local form is reserved for the emergency administrator.',
    continueMicrosoft: 'Continue with Microsoft',
    emergencyAdmin: 'Emergency administrator',
    adminUsername: 'Administrator username',
    adminPassword: 'Administrator password',
    adminHelper: 'Use the protected admin account only for recovery and access administration.',
    keepAdminSignedIn: 'Keep this emergency session signed in',
    emergencySignIn: 'Emergency admin sign in',
    signingIn: 'Signing in…',
    welcomeBack: 'Welcome back',
    entraManaged: 'Employee passwords and MFA are managed entirely by Microsoft Entra ID.',
    entraMissing: 'Microsoft sign-in is not configured yet. Employees cannot sign in until the Entra settings are supplied.',
    clearerPath: 'A clearer path from request to approval',
    heroLineOne: 'Every request.',
    heroLineTwo: 'One reliable record.',
    heroDescription: 'Replace scattered email threads with a controlled, searchable workflow for Purchasing and IT.',
    yourWork: 'Your work',
    visibleTeams: 'Track the tickets that need attention across your visible teams.',
    allTickets: 'All tickets',
    ticketSearchDescription: 'Search and manage every WCF and invoice issue visible to your teams.',
    workflowBoard: 'Workflow board',
    boardDescription: 'Move tickets through the approved workflow. Every role, assignment, and transition is still checked.',
    tableView: 'Table view',
    dragHelp: 'Drag enabled cards to the next valid column. Selecting an IT Manager still requires confirmation.',
    markAllRead: 'Mark all read',
    notificationDescription: 'Assignments, approvals, comments, and status changes that need your attention.',
    reportsDescription: 'Measure request volume, decision outcomes, overdue work, and approval speed.',
    performance: 'Performance',
    draft: 'Draft',
    submitted: 'Submitted',
    underReview: 'Under review',
    needsInformation: 'Needs information',
    awaitingApproval: 'Awaiting approval',
    approved: 'Approved',
    inProgress: 'In progress',
    done: 'Done',
    noTickets: 'No tickets',
    visibleTickets: 'visible tickets',
  },
  ar: {
    dashboard: 'لوحة المعلومات',
    board: 'لوحة سير العمل',
    tickets: 'التذاكر',
    createTicket: 'إنشاء تذكرة',
    notifications: 'الإشعارات',
    reports: 'التقارير',
    administration: 'الإدارة',
    project: 'المشروع',
    projectName: 'مكتب سير العمل',
    projectDescription: 'اعتمادات نماذج إنجاز العمل والفواتير',
    serviceFooter: 'مشروع سير العمل الداخلي',
    controlledAudit: 'اعتمادات مضبوطة وسجل تدقيق',
    signOut: 'تسجيل الخروج',
    switchLanguage: 'English',
    employeeMicrosoft: 'يسجّل الموظفون الدخول باستخدام Microsoft والمصادقة متعددة العوامل. النموذج المحلي مخصص لمسؤول الطوارئ فقط.',
    continueMicrosoft: 'المتابعة باستخدام Microsoft',
    emergencyAdmin: 'مسؤول الطوارئ',
    adminUsername: 'اسم مستخدم المسؤول',
    adminPassword: 'كلمة مرور المسؤول',
    adminHelper: 'استخدم حساب المسؤول المحمي فقط للاسترداد وإدارة الوصول.',
    keepAdminSignedIn: 'إبقاء جلسة الطوارئ مسجّلة',
    emergencySignIn: 'دخول مسؤول الطوارئ',
    signingIn: 'جارٍ تسجيل الدخول…',
    welcomeBack: 'مرحباً بعودتك',
    entraManaged: 'تتم إدارة كلمات مرور الموظفين والمصادقة متعددة العوامل بالكامل بواسطة Microsoft Entra ID.',
    entraMissing: 'لم يتم إعداد تسجيل الدخول عبر Microsoft بعد. لن يتمكن الموظفون من الدخول حتى تتم إضافة إعدادات Entra.',
    clearerPath: 'مسار أوضح من الطلب إلى الاعتماد',
    heroLineOne: 'كل طلب.',
    heroLineTwo: 'في سجل موثوق واحد.',
    heroDescription: 'استبدل سلاسل البريد المبعثرة بسير عمل مضبوط وقابل للبحث للمشتريات وتقنية المعلومات.',
    yourWork: 'عملك',
    visibleTeams: 'تابع التذاكر التي تحتاج إلى اهتمام ضمن الفرق المسموح لك برؤيتها.',
    allTickets: 'جميع التذاكر',
    ticketSearchDescription: 'ابحث عن جميع نماذج الإنجاز والفواتير الظاهرة لفرقك وأدرها.',
    workflowBoard: 'لوحة سير العمل',
    boardDescription: 'انقل التذاكر عبر سير العمل المعتمد مع التحقق من كل دور وتعيين وانتقال.',
    tableView: 'عرض الجدول',
    dragHelp: 'اسحب البطاقات المفعّلة إلى المرحلة التالية المسموحة. اختيار مدير تقنية المعلومات يحتاج إلى تأكيد.',
    markAllRead: 'تحديد الكل كمقروء',
    notificationDescription: 'التعيينات والاعتمادات والتعليقات وتغييرات الحالة التي تحتاج إلى اهتمامك.',
    reportsDescription: 'قياس حجم الطلبات ونتائج القرارات والعمل المتأخر وسرعة الاعتماد.',
    performance: 'الأداء',
    draft: 'مسودة',
    submitted: 'مقدّم',
    underReview: 'قيد المراجعة',
    needsInformation: 'بحاجة إلى معلومات',
    awaitingApproval: 'بانتظار الاعتماد',
    approved: 'معتمد',
    inProgress: 'قيد التنفيذ',
    done: 'منتهي',
    noTickets: 'لا توجد تذاكر',
    visibleTickets: 'تذاكر ظاهرة',
  },
}

type LanguageContextValue = {
  language: Language
  direction: 'ltr' | 'rtl'
  setLanguage: (language: Language) => void
  toggleLanguage: () => void
  t: (key: string, fallback?: string) => string
}

const LanguageContext = createContext<LanguageContextValue | null>(null)

export function LanguageProvider({ children }: { children: ReactNode }) {
  const [language, setLanguage] = useState<Language>(() => localStorage.getItem('workflow-service-desk-language') === 'ar' ? 'ar' : 'en')
  const direction = language === 'ar' ? 'rtl' : 'ltr'

  useEffect(() => {
    localStorage.setItem('workflow-service-desk-language', language)
    document.documentElement.lang = language
    document.documentElement.dir = direction
  }, [language, direction])

  const value = useMemo<LanguageContextValue>(() => ({
    language,
    direction,
    setLanguage,
    toggleLanguage: () => setLanguage(current => current === 'en' ? 'ar' : 'en'),
    t: (key, fallback) => messages[language][key] ?? fallback ?? key,
  }), [language, direction])

  return <LanguageContext.Provider value={value}>{children}</LanguageContext.Provider>
}

export function useLanguage() {
  const value = useContext(LanguageContext)
  if (!value) throw new Error('LanguageProvider is missing')
  return value
}
