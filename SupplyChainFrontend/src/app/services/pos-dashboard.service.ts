import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiResponse } from './inventory.service';
import { environment } from '../../environments/environment';

// GET api/pos/dashboard — mirrors SMS.Modules.Pos.Models.PosDashboardModel. A part is null when the user may not see it.

export interface PosDashboardDay { date: string; netTotal: number; billCount: number; returnCount: number; }

export interface PosDashboardShift {
  uuid: string; shiftNumber: string; storeName: string; terminalName: string; openedByName: string; openedAt: string; expectedCash: number;
}

export interface PosDashboard {
  currencyCode?: string | null;
  today?: PosDashboardDay | null;
  /** Seven days, oldest first; the last one is today. */
  lastDays?: PosDashboardDay[] | null;
  openShifts?: PosDashboardShift[] | null;
}

@Injectable({ providedIn: 'root' })
export class PosDashboardService {
  private readonly http = inject(HttpClient);

  get(): Observable<ApiResponse<PosDashboard>> {
    return this.http.get<ApiResponse<PosDashboard>>(`${environment.apiUrl}/pos/dashboard`);
  }
}
