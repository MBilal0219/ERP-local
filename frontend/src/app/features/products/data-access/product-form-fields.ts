import { FormDef } from '../../../shared/form-design/form-design';

/** The item master in the Form Designer: the fields a company may rename, hide, require, lock or reorder. */
export const PRODUCT_FORM: FormDef = {
  key: 'product',
  title: 'Item master',
  fields: [
    { key: 'name', card: 'Basics', label: 'Name', canHide: false, canRequire: false, canLock: true },
    { key: 'nameUr', card: 'Basics', label: 'Name in Urdu', canHide: true, canRequire: true, canLock: true },
    { key: 'sku', card: 'Basics', label: 'SKU', canHide: true, canRequire: false, canLock: false },
    { key: 'type', card: 'Basics', label: 'Type', canHide: false, canRequire: false, canLock: false },
    { key: 'brand', card: 'Basics', label: 'Brand', canHide: true, canRequire: true, canLock: true },
    { key: 'familyId', card: 'Basics', label: 'Family', canHide: true, canRequire: true, canLock: true },
    { key: 'categoryId', card: 'Basics', label: 'Department', canHide: true, canRequire: true, canLock: true },
    { key: 'minimumLevel', card: 'Stock unit', label: 'Minimum', canHide: true, canRequire: true, canLock: true },
    { key: 'reorderLevel', card: 'Stock unit', label: 'Reorder', canHide: true, canRequire: true, canLock: true },
    { key: 'weightPerPieceG', card: 'Stock unit', label: 'Weight per piece (g)', canHide: true, canRequire: true, canLock: true },
    { key: 'preferredVendorId', card: 'Vendor & tracking', label: 'Preferred vendor', canHide: true, canRequire: true, canLock: false },
    { key: 'costRate', card: 'Cost & tax', label: 'Cost rate', canHide: true, canRequire: true, canLock: true },
    { key: 'hsCode', card: 'Cost & tax', label: 'H.S. code', canHide: true, canRequire: true, canLock: true },
    { key: 'externalQr', card: 'Picture & QR', label: 'External QR', canHide: true, canRequire: true, canLock: true },
    { key: 'notes', card: 'Notes', label: 'Notes', canHide: true, canRequire: true, canLock: true },
  ],
};
