/** A51: the super admin's product catalog pages. */
export const CATALOG_ROUTES = {
  dashboard: '/portal/pages/system/product-catalog',
  categories: '/portal/pages/system/product-catalog/categories',
  products: '/portal/pages/system/product-catalog/products',
  suggestions: '/portal/pages/system/product-catalog/suggestions'
};

export const CATALOG_PRODUCT_STATUSES = ['Active', 'Draft', 'Deprecated'];

export function statusTone(status: string): string {
  switch (status) {
    case 'Active':
    case 'Approved': return 'ok';
    case 'Draft':
    case 'Pending': return 'wn';
    case 'Deleted':
    case 'Rejected': return 'er';
    default: return '';
  }
}
