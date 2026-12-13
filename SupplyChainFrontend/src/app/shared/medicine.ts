/**
 * Pharmacy — a medicine's details. The fields exist on screen only with the Pharmacy module (MODULE_PHARMACY);
 * the server leaves them out of its answers and refuses them without it.
 */
export const PHARMACY_MODULE = 'MODULE_PHARMACY';

export interface MedicineDetails {
  genericName?: string | null;
  strength?: string | null;
  dosageForm?: string | null;
  packSize?: string | null;
  drapRegNo?: string | null;
}

export interface MedicineField { key: keyof MedicineDetails; label: string; max: number; placeholder: string; }

/** The lengths are the server's. */
export const MEDICINE_FIELDS: MedicineField[] = [
  { key: 'genericName', label: 'Salt / generic name', max: 300, placeholder: 'e.g. Paracetamol' },
  { key: 'strength',    label: 'Strength',            max: 100, placeholder: 'e.g. 500 mg' },
  { key: 'dosageForm',  label: 'Dosage form',         max: 100, placeholder: 'e.g. Tablet' },
  { key: 'packSize',    label: 'Pack size',           max: 100, placeholder: "e.g. 10 x 10's" },
  { key: 'drapRegNo',   label: 'DRAP registration no.', max: 50, placeholder: 'e.g. 012345' }
];

/** All five fields, trimmed, a blank one as null. Sent whole: the server replaces all five, and all blank removes them. */
export function medicinePayload(value: MedicineDetails | null | undefined): MedicineDetails {
  const out: MedicineDetails = {};
  for (const f of MEDICINE_FIELDS) out[f.key] = value?.[f.key]?.trim() || null;
  return out;
}

export function hasMedicine(value: MedicineDetails | null | undefined): boolean {
  return MEDICINE_FIELDS.some(f => !!value?.[f.key]?.trim());
}

/** "Paracetamol · 500 mg · Tablet" for a list row; empty when there is nothing to say. */
export function medicineSummary(value: MedicineDetails | null | undefined): string {
  return [value?.genericName, value?.strength, value?.dosageForm, value?.packSize].filter(v => !!v).join(' \u00b7 ');
}
