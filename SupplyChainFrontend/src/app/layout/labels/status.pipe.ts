import { Pipe, PipeTransform, inject } from '@angular/core';
import { flowLabel } from '../../shared/flow/flow-tone';
import { Labels, findLabel } from './labels';
import type { LabelKey } from './labels.en';

/** What a status code reads as: {{ 'PARTIALLY_PAID' | status }}. A code no list has is shown as "Like this". */
@Pipe({ name: 'status', standalone: true, pure: false })
export class StatusPipe implements PipeTransform {
    private readonly labels = inject(Labels);
    transform(code: string | null | undefined): string {
        return code ? (findLabel(`status.${code}` as LabelKey, this.labels.industry(), this.labels.language()) ?? flowLabel(code)) : '';
    }
}
