import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { ApiResponse } from './inventory.service';
import { environment } from '../../environments/environment';

// api/receive-stock — mirrors SMS.Modules.Warehouse.Models.ReceiveStockModels.

export interface ReceiveItem {
  variantUuid: string;
  productUuid: string;
  name: string;
  sku: string;
  barcode?: string | null;
  unit?: string | null;
  packSize?: string | null;
  /** Batch number and expiry date are required. */
  batchRequired: boolean;
  toReview: boolean;
  lastPrice?: number | null;
  salePrice?: number | null;
  mrp?: number | null;
}

export interface ReceiveOrderLine {
  poLineUuid: string;
  description: string;
  specification?: string | null;
  unit?: string | null;
  waiting: number;
  price: number;
  requiresInspection: boolean;
  item?: ReceiveItem | null;
}

export interface ReceiveOrder {
  uuid: string;
  poNumber: string;
  status: string;
  orderDate: string;
  total: number;
  qtyWaiting: number;
  warehouseUuid?: string | null;
  lines: ReceiveOrderLine[];
}

export interface ReceiveLine {
  poLineUuid?: string | null;
  variantUuid?: string | null;
  description: string;
  unit?: string | null;
  batchNumber?: string | null;
  /** yyyy-MM-dd */
  expiryDate?: string | null;
  quantity: number;
  free: number;
  rejected: number;
  rejectionReason?: string | null;
  price: number;
  salePrice?: number | null;
}

export interface ReceiveRequest {
  uuid: string;
  finish: boolean;
  supplierId: string;
  supplierName: string;
  billNumber?: string | null;
  billTotal?: number | null;
  poUuid?: string | null;
  warehouseUuid?: string | null;
  receivedAt: string;
  deliveryNoteNo?: string | null;
  vehicleNo?: string | null;
  driverName?: string | null;
  notes?: string | null;
  sameBillAgain?: boolean;
  lines: ReceiveLine[];
}

export interface ReceiveResult { uuid: string; grnNumber: string; status: string; }
export interface SavedReceipt extends ReceiveRequest { grnNumber: string; status: string; items: ReceiveItem[]; }

@Injectable({ providedIn: 'root' })
export class ReceiveStockService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiUrl}/receive-stock`;

  auditOn(): Observable<boolean> { return this.http.get<ApiResponse<{ auditOn: boolean }>>(`${this.url}/settings`).pipe(map((r) => !!r.result?.auditOn)); }
  setAudit(on: boolean): Observable<boolean> { return this.http.put<ApiResponse<{ auditOn: boolean }>>(`${this.url}/settings/audit`, { on }).pipe(map((r) => !!r.result?.auditOn)); }
  orders(supplierId: string): Observable<ReceiveOrder[]> { return this.http.get<ApiResponse<ReceiveOrder[]>>(`${this.url}/orders`, { params: { supplierId } }).pipe(map((r) => r.result ?? [])); }
  search(search: string): Observable<ReceiveItem[]> { return this.items(new HttpParams().set('search', search)); }
  byBarcode(barcode: string): Observable<ReceiveItem[]> { return this.items(new HttpParams().set('barcode', barcode)); }
  /** False when the item already has another barcode, which is kept. */
  linkBarcode(variantUuid: string, barcode: string): Observable<boolean> { return this.http.put<ApiResponse<boolean>>(`${this.url}/items/${variantUuid}/barcode`, { barcode }).pipe(map((r) => !!r.result)); }
  saved(uuid: string): Observable<SavedReceipt> { return this.http.get<ApiResponse<SavedReceipt>>(`${this.url}/${uuid}`).pipe(map((r) => r.result!)); }
  save(request: ReceiveRequest): Observable<ReceiveResult> { return this.http.post<ApiResponse<ReceiveResult>>(this.url, request).pipe(map((r) => r.result!)); }

  private items(params: HttpParams): Observable<ReceiveItem[]> { return this.http.get<ApiResponse<ReceiveItem[]>>(`${this.url}/items`, { params }).pipe(map((r) => r.result ?? [])); }
}
