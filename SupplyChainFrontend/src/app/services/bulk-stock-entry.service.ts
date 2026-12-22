import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiResponse } from './inventory.service';

/** Filters of the bulk stock grid. The pharmacy ones (salt, form, manufacturer) match only products that have those details. */
export interface BulkGridFilter {
  search?: string;
  categoryId?: number | null;
  salt?: string | null;
  form?: string | null;
  manufacturer?: string | null;
  brand?: string | null;
  supplierUuid?: string | null;
  zeroStockOnly?: boolean;
  warehouseUuid?: string | null;
  page?: number;
  pageSize?: number;
}

export interface BulkGridRow {
  variantUuid: string;
  productUuid: string;
  sku: string;
  name: string;
  categoryName?: string | null;
  genericName?: string | null;
  strength?: string | null;
  dosageForm?: string | null;
  manufacturer?: string | null;
  brand?: string | null;
  isMedicine: boolean;
  batchRequired: boolean;
  expiryRequired: boolean;
  onHand: number;
  purchasePrice: number;
  sellingPrice?: number | null;
  mrp?: number | null;
  reorderLevel?: number | null;
}

export interface BulkGridPage { items: BulkGridRow[]; total: number; page: number; pageSize: number; }

export interface BulkGridFacets {
  categories: { id: number; name: string }[];
  salts: string[];
  forms: string[];
  manufacturers: string[];
  brands: string[];
  suppliers: { id: string; name: string }[];
}

/** One line of a draft, as the server stores it. expiryDate is a calendar day, yyyy-MM-dd. */
export interface BulkLine {
  variantUuid: string;
  quantity?: number | null;
  batchNumber?: string | null;
  expiryDate?: string | null;
  unitCost?: number | null;
  sellingPrice?: number | null;
  reorderLevel?: number | null;
  sku?: string | null;
  productName?: string | null;
  isMedicine?: boolean;
}

export interface BulkIssue { row: number; sku?: string | null; field: string; code: string; message: string; }

export interface BulkEntry {
  uuid: string;
  entryNumber: string;
  warehouseUuid: string;
  warehouseName: string;
  status: 'DRAFT' | 'POSTED';
  notes?: string | null;
  createdDate: string;
  postedAt?: string | null;
  lines: BulkLine[];
  issues: BulkIssue[];
  /** Goes up with every save; sent back so that a save over someone else's change is refused. */
  version?: number;
}

export interface BulkEntryListItem {
  uuid: string;
  entryNumber: string;
  warehouseName: string;
  status: string;
  lineCount: number;
  createdDate: string;
  postedAt?: string | null;
  /** Started by the person asking. */
  isMine?: boolean;
}

export interface BulkSaveRequest { warehouseUuid: string; notes?: string | null; lines: BulkLine[]; version?: number | null; }

export interface BulkPostResult { uuid: string; entryNumber: string; stockLines: number; productsUpdated: number; }

/** Bulk stock entry: api/bulk-stock-entries. Catalog products synced into the organization get their first stock here. */
@Injectable({ providedIn: 'root' })
export class BulkStockEntryService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/bulk-stock-entries`;

  grid(filter: BulkGridFilter): Observable<ApiResponse<BulkGridPage>> {
    return this.http.get<ApiResponse<BulkGridPage>>(`${this.base}/grid`, { params: this.params(filter) });
  }

  filters(): Observable<ApiResponse<BulkGridFacets>> {
    return this.http.get<ApiResponse<BulkGridFacets>>(`${this.base}/filters`);
  }

  list(status?: string): Observable<ApiResponse<BulkEntryListItem[]>> {
    return this.http.get<ApiResponse<BulkEntryListItem[]>>(this.base, { params: status ? { status } : {} });
  }

  get(uuid: string): Observable<ApiResponse<BulkEntry>> {
    return this.http.get<ApiResponse<BulkEntry>>(`${this.base}/${uuid}`);
  }

  /** Creates the draft, or replaces the lines of the one given. */
  save(uuid: string | null, body: BulkSaveRequest): Observable<ApiResponse<BulkEntry>> {
    return uuid
      ? this.http.put<ApiResponse<BulkEntry>>(`${this.base}/${uuid}`, body)
      : this.http.post<ApiResponse<BulkEntry>>(this.base, body);
  }

  discard(uuid: string): Observable<ApiResponse> {
    return this.http.delete<ApiResponse>(`${this.base}/${uuid}`);
  }

  post(uuid: string): Observable<ApiResponse<BulkPostResult>> {
    return this.http.post<ApiResponse<BulkPostResult>>(`${this.base}/${uuid}/post`, {});
  }

  /** Empty and null filters are left off the query, so the server sees only what the user chose. */
  params(filter: BulkGridFilter): HttpParams {
    let params = new HttpParams();
    const set = (key: string, value: unknown) => {
      if (value === null || value === undefined || value === '' || value === false) return;
      params = params.set(key, String(value));
    };
    set('search', filter.search?.trim());
    set('categoryId', filter.categoryId);
    set('salt', filter.salt);
    set('form', filter.form);
    set('manufacturer', filter.manufacturer);
    set('brand', filter.brand);
    set('supplierUuid', filter.supplierUuid);
    set('zeroStockOnly', filter.zeroStockOnly);
    set('warehouseUuid', filter.warehouseUuid);
    set('page', filter.page);
    set('pageSize', filter.pageSize);
    return params;
  }
}
