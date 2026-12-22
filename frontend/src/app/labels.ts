/** أسماء القطاعات (TradingView) بالعربي. أي قطاع مش في القائمة بيظهر باسمه الأصلي. */
const SECTORS_AR: Record<string, string> = {
  'Commercial Services': 'الخدمات التجارية',
  'Communications': 'الاتصالات',
  'Consumer Durables': 'السلع المعمرة',
  'Consumer Non-Durables': 'السلع الاستهلاكية',
  'Consumer Services': 'الخدمات الاستهلاكية',
  'Distribution Services': 'خدمات التوزيع',
  'Electronic Technology': 'التكنولوجيا الإلكترونية',
  'Energy Minerals': 'الطاقة والمعادن',
  'Finance': 'المالية والعقارات',
  'Health Services': 'الخدمات الصحية',
  'Health Technology': 'الرعاية الصحية والأدوية',
  'Industrial Services': 'الخدمات الصناعية',
  'Miscellaneous': 'متنوعة',
  'Non-Energy Minerals': 'المعادن ومواد البناء',
  'Process Industries': 'الصناعات التحويلية',
  'Producer Manufacturing': 'التصنيع',
  'Retail Trade': 'تجارة التجزئة',
  'Technology Services': 'خدمات التكنولوجيا',
  'Transportation': 'النقل',
  'Utilities': 'المرافق'
};

export function sectorAr(sector: string | null | undefined): string {
  if (!sector) return '—';
  return SECTORS_AR[sector] ?? sector;
}

export type IndexFilter = '' | 'EGX30' | 'EGX70' | 'EGX100';

export const INDEX_OPTIONS: { key: IndexFilter; label: string }[] = [
  { key: '', label: 'الكل' },
  { key: 'EGX30', label: 'EGX30' },
  { key: 'EGX70', label: 'EGX70' },
  { key: 'EGX100', label: 'EGX100' }
];

interface Members { egx30: boolean; egx70: boolean; egx100: boolean; sharia: boolean; }

/** هل السهم يطابق فلتر المؤشر + فلتر الشريعة؟ */
export function matchesMembership(s: Members, index: IndexFilter, shariaOnly: boolean): boolean {
  if (shariaOnly && !s.sharia) return false;
  switch (index) {
    case 'EGX30': return s.egx30;
    case 'EGX70': return s.egx70;
    case 'EGX100': return s.egx100;
    default: return true;
  }
}

/** الاسم بالعربي لو متاح، وإلا الإنجليزي. */
export function displayName(s: { name: string; nameAr?: string | null }): string {
  return s.nameAr || s.name;
}
