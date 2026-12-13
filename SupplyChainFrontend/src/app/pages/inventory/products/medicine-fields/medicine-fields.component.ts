import { Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { InputTextModule } from 'primeng/inputtext';
import { MEDICINE_FIELDS, MedicineDetails } from '../../../../shared/medicine';

/** The `medicine` group of a product form. */
export function medicineGroup(): FormGroup {
  return new FormGroup(Object.fromEntries(MEDICINE_FIELDS.map(f => [f.key, new FormControl('', Validators.maxLength(f.max))])));
}

/** The server's details as the group's value; a product without any empties it. */
export function medicineFormValue(value: MedicineDetails | null | undefined): Record<string, string> {
  return Object.fromEntries(MEDICINE_FIELDS.map(f => [f.key, value?.[f.key] ?? '']));
}

/** A medicine's details, shared by the product create/edit page and the detail page's edit dialog. */
@Component({
  selector: 'app-medicine-fields',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, InputTextModule],
  template: `
<div class="sf-fields" [formGroup]="group" data-testid="medicine-fields">
  <div class="sf-fld" *ngFor="let f of fields" [class.span-2]="f.key === 'genericName'">
    <label [for]="'med-' + f.key">{{ f.label }}</label>
    <input pInputText [id]="'med-' + f.key" [formControlName]="f.key" [attr.maxlength]="f.max" [placeholder]="f.placeholder"
           [attr.data-testid]="'med-' + f.key" class="w-full" />
  </div>
</div>
  `,
  styles: [`.w-full { width: 100%; }`]
})
export class MedicineFieldsComponent {
  @Input({ required: true }) group!: FormGroup;
  readonly fields = MEDICINE_FIELDS;
}
