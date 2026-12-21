import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/**
 * Maximum retail price (MRP). DRAP prints one on every medicine pack in Pakistan: sell at or below it, never above.
 * The server refuses a selling price above the MRP; this lets the form say so before the round trip.
 */
export function mrpExceeded(sellingPrice: number | null | undefined, mrp: number | null | undefined): boolean {
  return sellingPrice != null && mrp != null && sellingPrice > mrp;
}

/** Form-group validator for a group with `sellingPrice` and `mrp` controls: error `aboveMrp` when the price is over the MRP. */
export const mrpValidator: ValidatorFn = (group: AbstractControl): ValidationErrors | null =>
  mrpExceeded(group.get('sellingPrice')?.value, group.get('mrp')?.value) ? { aboveMrp: true } : null;

export const MRP_MESSAGE = 'The selling price is above the MRP. A medicine cannot be sold above its maximum retail price.';
