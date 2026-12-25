import { Component, OnInit, computed, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { ButtonModule } from 'primeng/button';
import { CalendarModule } from 'primeng/calendar';
import { DialogModule } from 'primeng/dialog';
import { DropdownModule } from 'primeng/dropdown';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { TableModule } from 'primeng/table';
import { TabViewModule } from 'primeng/tabview';
import { TagModule } from 'primeng/tag';
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { ToggleSwitchModule } from 'primeng/toggleswitch';
import { TooltipModule } from 'primeng/tooltip';
import { MessageService } from 'primeng/api';

import {
  AllocationService, AllocationSummary, AllocationRuleDefinition, AllocationRunResult, AvailabilityResult,
  DemandAllocationSummary, DEMAND_TYPE_OPTIONS, PRIORITY_OPTIONS, SORT_FIELD_OPTIONS
} from '../../../services/allocation.service';
import { InventoryService, ProductListItemModel, WarehouseModel } from '../../../services/inventory.service';
import { AuthService } from '../../service/auth.service';
import {
  ProductVariantPickerComponent, VariantPickerSelection
} from '../../../shared/product-variant-picker/product-variant-picker.component';
import { FLOW } from '../../../shared/flow';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { StatusPipe } from '../../../layout/labels/status.pipe';

const RUN_PERMISSION   = 'ALLOCATION_RUN';
const ADMIN_PERMISSION = 'ALLOCATION_ADMIN';

/**
 * A30 §29.4 — the allocation dashboard: for one variant, what is on hand, reserved, expected and
 * asked for; who holds what; and the levers (run, release, move, cancel, register) behind it.
 */
@Component({
  selector: 'app-allocations',
  standalone: true,
  imports: [
    CommonModule, FormsModule, ReactiveFormsModule,
    ButtonModule, CalendarModule, DialogModule, DropdownModule, InputNumberModule, InputTextModule, MessageModule,
    TableModule, TabViewModule, TagModule, TextareaModule, ToastModule, ToggleSwitchModule, TooltipModule,
    ProductVariantPickerComponent,
    LabelPipe, StatusPipe, ...FLOW
  ],
  templateUrl: './allocations.component.html',
  styleUrls: ['./allocations.component.scss'],
  providers: [MessageService]
})
export class AllocationsComponent implements OnInit {
  private readonly labels = inject(Labels);
  /** A code in the reader's words; one with no word is shown as it is. */
  word(kind: 'demand' | 'priority' | 'sort', code: string | number): string {
    const key = `${kind}.${code}`, text = this.labels.get(key as LabelKey);
    return text === key ? String(code) : text;
  }
  private readonly words = computed(() => ({
    demands: DEMAND_TYPE_OPTIONS.map(o => ({ value: o.value, label: this.word('demand', o.value) })),
    priorities: PRIORITY_OPTIONS.map(o => ({ value: o.value, label: this.word('priority', o.value) })),
    sorts: SORT_FIELD_OPTIONS.map(o => ({ value: o.value, label: this.word('sort', o.value) })),
    directions: ['ASC', 'DESC'].map(value => ({ value, label: this.word('sort', value) }))
  }));
  get demandTypeOptions() { return this.words().demands; }
  get priorityOptions() { return this.words().priorities; }
  get sortFieldOptions() { return this.words().sorts; }
  get directionOptions() { return this.words().directions; }

  products: ProductListItemModel[] = [];
  warehouses: WarehouseModel[] = [];
  warehouseOptions: { label: string; value: string | null }[] = [];
  isLoadingCatalog = true;

  selection: VariantPickerSelection | null = null;
  selectedWarehouseUuid: string | null = null;
  filterDemandType: string | null = null;

  // The listing loads every open demand across every variant as soon as the catalogue is ready —
  // no variant pick required. The picker, warehouse and demand-type dropdowns above it are then
  // optional filters on that same listing, not a gate in front of it.
  demands: DemandAllocationSummary[] = [];
  isLoadingDemands = false;
  demandsLoadFailed = false;

  // The variant-specific deep dive (on-hand/reserved/available and the actual hold records) —
  // still necessarily per-variant, since "availability" only means something for one variant at
  // a time. Populated once a variant is picked, or a demand row is inspected.
  availability: AvailabilityResult | null = null;
  allocations: AllocationSummary[] = [];
  allocationsTotal = 0;
  isLoading = false;
  loadFailed = false;
  isRunning = false;
  lastRun: AllocationRunResult | null = null;

  activeTab = 0;
  rules: AllocationRuleDefinition[] = [];
  rulesDraft: AllocationRuleDefinition[] = [];
  isLoadingRules = false;
  isSavingRules = false;
  private rulesLoaded = false;

  releaseTarget: AllocationSummary | null = null;
  releaseReason = '';
  moveTarget: AllocationSummary | null = null;
  moveForm: FormGroup;
  cancelTarget: DemandAllocationSummary | null = null;
  cancelReason = '';
  registerVisible = false;
  registerForm: FormGroup;
  isSaving = false;

  constructor(
    private fb: FormBuilder,
    private service: AllocationService,
    private inventoryService: InventoryService,
    private authService: AuthService,
    private messageService: MessageService
  ) {
    this.moveForm = this.fb.group({
      toDemandUuid: [null, Validators.required],
      quantity:     [null, [Validators.required, Validators.min(0.0001)]],
      reason:       ['', [Validators.required, Validators.maxLength(500)]]
    });
    this.registerForm = this.fb.group({
      demandType:    ['SALES_ORDER', Validators.required],
      reference:     ['', [Validators.required, Validators.maxLength(50)]],
      requiredQty:   [null, [Validators.required, Validators.min(0.0001)]],
      requiredDate:  [null, Validators.required],
      priority:      [1, Validators.required],
      warehouseUuid: [null]
    });
  }

  get canRun(): boolean   { return this.authService.hasPermission(RUN_PERMISSION); }
  get canAdmin(): boolean { return this.authService.hasPermission(ADMIN_PERMISSION); }
  get variantUuid(): string | null { return this.selection?.variantUuid ?? null; }

  /** Open demands the move dialog can send stock to: same variant, not the one it comes from. */
  get moveTargets(): { label: string; value: string }[] {
    return this.demands
      .filter(d => d.status === 'OPEN' && d.uuid !== this.moveTarget?.demandRegistryUuid && d.shortage > 0)
      .map(d => ({ label: this.labels.get('alloc.target', { number: d.reference, kind: this.word('demand', d.demandType), n: d.shortage }), value: d.uuid }));
  }

  ngOnInit(): void {
    forkJoin({
      products:   this.inventoryService.getProducts({ activeOnly: true, pageSize: 500 }).pipe(catchError(() => of(null))),
      warehouses: this.inventoryService.getWarehouses().pipe(catchError(() => of(null)))
    }).subscribe(({ products, warehouses }) => {
      this.isLoadingCatalog = false;
      this.products = products?.result?.data ?? [];
      this.warehouses = (warehouses?.result ?? []).filter(w => w.isActive !== false);
      this.warehouseOptions = [
        { label: this.labels.get('list.allWarehouses'), value: null },
        ...this.warehouses.map(w => ({ label: w.name, value: w.uuid }))
      ];
      if (!products || !warehouses) {
        this.messageService.add({ severity: 'warn', summary: this.labels.get('list.warning'), detail: this.labels.get('alloc.someMissing') });
      }
      this.loadDemands();
    });
  }

  onSelection(selection: VariantPickerSelection): void {
    this.selection = selection.variantUuid ? selection : null;
    this.lastRun = null;
    // An explicit pick from the filter row narrows the listing to that variant, same as choosing
    // a warehouse or demand type does — unlike inspectDemand(), which only opens the detail panel
    // below without touching what the listing shows.
    this.loadDemands();
    this.refreshVariantDetail();
  }

  onWarehouseChange(): void {
    this.loadDemands();
    this.refreshVariantDetail();
  }

  onDemandTypeFilterChange(): void {
    this.loadDemands();
  }

  clearFilters(): void {
    this.selection = null;
    this.selectedWarehouseUuid = null;
    this.filterDemandType = null;
    this.lastRun = null;
    this.loadDemands();
    this.refreshVariantDetail();
  }

  /** Opens the availability/allocations panel for one row without narrowing the listing above it. */
  inspectDemand(d: DemandAllocationSummary): void {
    if (!d.variantUuid) return;
    this.selection = {
      productUuid: d.productUuid ?? null,
      productName: d.productName ?? null,
      variantId: null,
      variantUuid: d.variantUuid,
      variantSku: d.variantSku ?? null,
      variantName: d.variantName ?? null,
      purchasePrice: null,
      uomCode: null
    };
    this.lastRun = null;
    this.refreshVariantDetail();
  }

  loadDemands(): void {
    this.isLoadingDemands = true;
    this.demandsLoadFailed = false;
    this.service.getDemands(this.variantUuid, true, this.filterDemandType, this.selectedWarehouseUuid).subscribe({
      next: (res) => {
        this.isLoadingDemands = false;
        this.demands = res.result ?? [];
      },
      error: () => {
        this.isLoadingDemands = false;
        this.demandsLoadFailed = true;
      }
    });
  }

  refreshVariantDetail(): void {
    const variantUuid = this.variantUuid;
    if (!variantUuid) {
      this.availability = null;
      this.allocations = [];
      this.allocationsTotal = 0;
      return;
    }

    this.isLoading = true;
    this.loadFailed = false;
    forkJoin({
      availability: this.service.getAvailability(variantUuid, this.selectedWarehouseUuid),
      allocations:  this.service.getAllocations({ variantUuid, warehouseUuid: this.selectedWarehouseUuid ?? undefined, pageSize: 200 })
    }).subscribe({
      next: ({ availability, allocations }) => {
        this.isLoading = false;
        this.availability = availability.result ?? null;
        this.allocations = allocations.result?.items ?? [];
        this.allocationsTotal = allocations.result?.total ?? 0;
      },
      error: () => {
        this.isLoading = false;
        this.loadFailed = true;
      }
    });
  }

  private reloadAll(): void {
    this.loadDemands();
    this.refreshVariantDetail();
  }

  run(): void {
    const variantUuid = this.variantUuid;
    if (!variantUuid || this.isRunning) return;
    this.isRunning = true;
    this.service.run(variantUuid, this.selectedWarehouseUuid).subscribe({
      next: (res) => {
        this.isRunning = false;
        this.lastRun = res.result ?? null;
        const r = this.lastRun;
        this.messageService.add({
          severity: 'success', summary: this.labels.get('alloc.ran'),
          detail: r ? this.labels.get('alloc.lastRun', { n: r.demandsEvaluated, kept: r.quantityReserved, coming: r.quantityPlanned, short: r.shortage }) : ''
        });
        this.reloadAll();
      },
      error: (err) => {
        this.isRunning = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err.error?.message || this.labels.get('alloc.notRun') });
      }
    });
  }

  // ── Release ───────────────────────────────────────────────────────────────

  openRelease(allocation: AllocationSummary): void {
    this.releaseTarget = allocation;
    this.releaseReason = '';
  }

  confirmRelease(): void {
    if (!this.releaseTarget || !this.releaseReason.trim()) return;
    this.isSaving = true;
    this.service.release(this.releaseTarget.uuid, this.releaseReason.trim()).subscribe({
      next: () => {
        this.isSaving = false;
        this.releaseTarget = null;
        this.messageService.add({ severity: 'success', summary: this.labels.get('list.done'), detail: this.labels.get('alloc.released') });
        this.reloadAll();
      },
      error: (err) => {
        this.isSaving = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err.error?.message || this.labels.get('alloc.notReleased') });
      }
    });
  }

  // ── Move ──────────────────────────────────────────────────────────────────

  openMove(allocation: AllocationSummary): void {
    this.moveTarget = allocation;
    this.moveForm.reset({ toDemandUuid: null, quantity: allocation.allocatedQty - allocation.consumedQty, reason: '' });
  }

  confirmMove(): void {
    if (!this.moveTarget || this.moveForm.invalid) { this.moveForm.markAllAsTouched(); return; }
    const v = this.moveForm.value;
    this.isSaving = true;
    this.service.reallocate(this.moveTarget.uuid, v.toDemandUuid, v.quantity, v.reason.trim()).subscribe({
      next: () => {
        this.isSaving = false;
        this.moveTarget = null;
        this.messageService.add({ severity: 'success', summary: this.labels.get('list.done'), detail: this.labels.get('alloc.moved') });
        this.reloadAll();
      },
      error: (err) => {
        this.isSaving = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err.error?.message || this.labels.get('alloc.notMoved') });
      }
    });
  }

  // ── Cancel a demand ───────────────────────────────────────────────────────

  openCancel(demand: DemandAllocationSummary): void {
    this.cancelTarget = demand;
    this.cancelReason = '';
  }

  confirmCancel(): void {
    if (!this.cancelTarget || !this.cancelReason.trim()) return;
    this.isSaving = true;
    this.service.cancelDemand(this.cancelTarget.uuid, this.cancelReason.trim()).subscribe({
      next: () => {
        this.isSaving = false;
        this.cancelTarget = null;
        this.messageService.add({ severity: 'success', summary: this.labels.get('list.done'), detail: this.labels.get('alloc.cancelled') });
        this.reloadAll();
      },
      error: (err) => {
        this.isSaving = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err.error?.message || this.labels.get('alloc.notCancelled') });
      }
    });
  }

  // ── Register a demand by hand ─────────────────────────────────────────────

  openRegister(): void {
    this.registerForm.reset({
      demandType: 'SALES_ORDER', reference: '', requiredQty: null, requiredDate: null, priority: 1,
      warehouseUuid: this.selectedWarehouseUuid
    });
    this.registerVisible = true;
  }

  confirmRegister(): void {
    const variantUuid = this.variantUuid;
    if (!variantUuid || this.registerForm.invalid) { this.registerForm.markAllAsTouched(); return; }
    const v = this.registerForm.value;
    this.isSaving = true;
    this.service.registerDemand({
      demandType: v.demandType,
      demandUuid: crypto.randomUUID(),
      reference: v.reference.trim(),
      variantUuid,
      warehouseUuid: v.warehouseUuid ?? undefined,
      requiredQty: v.requiredQty,
      requiredDate: this.toIsoDate(v.requiredDate),
      priority: v.priority,
      allocate: true
    }).subscribe({
      next: (res) => {
        this.isSaving = false;
        this.registerVisible = false;
        const d = res.result;
        this.messageService.add({
          severity: 'success', summary: this.labels.get('list.saved'),
          detail: d ? this.labels.get('alloc.added', { number: d.reference, kept: d.reservedQty, coming: d.plannedQty, short: d.shortage }) : ''
        });
        this.reloadAll();
      },
      error: (err) => {
        this.isSaving = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err.error?.message || this.labels.get('list.notSaved') });
      }
    });
  }

  // ── Rules ─────────────────────────────────────────────────────────────────

  onTabChange(index: number): void {
    this.activeTab = index;
    if (index === 1 && !this.rulesLoaded) this.loadRules();
  }

  loadRules(): void {
    this.isLoadingRules = true;
    this.service.getRules().subscribe({
      next: (res) => {
        this.isLoadingRules = false;
        this.rulesLoaded = true;
        this.rules = res.result ?? [];
        this.rulesDraft = this.rules.map(r => ({ ...r }));
      },
      error: () => {
        this.isLoadingRules = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('alloc.rulesFailed') });
      }
    });
  }

  addRule(): void {
    const next = (this.rulesDraft.length + 1) * 10;
    this.rulesDraft = [...this.rulesDraft, {
      ruleName: '', priorityOrder: next, demandTypeFilter: null, sortField: 'REQUIRED_DATE', sortDirection: 'ASC', isActive: true
    }];
  }

  removeRule(index: number): void {
    this.rulesDraft = this.rulesDraft.filter((_, i) => i !== index);
  }

  resetRules(): void {
    this.rulesDraft = [];
  }

  get rulesValid(): boolean {
    return this.rulesDraft.every(r => r.ruleName.trim().length > 0 && !!r.sortField);
  }

  saveRules(): void {
    if (!this.rulesValid) return;
    this.isSavingRules = true;
    this.service.setRules(this.rulesDraft.map(r => ({ ...r, ruleName: r.ruleName.trim() }))).subscribe({
      next: (res) => {
        this.isSavingRules = false;
        this.rules = res.result ?? [];
        this.rulesDraft = this.rules.map(r => ({ ...r }));
        this.messageService.add({
          severity: 'success', summary: this.labels.get('list.saved'),
          detail: this.labels.get(this.rules.length ? 'alloc.rulesSaved' : 'alloc.rulesUsual')
        });
      },
      error: (err) => {
        this.isSavingRules = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('stock.notSaved'), detail: err.error?.message || this.labels.get('list.notSaved') });
      }
    });
  }

  // ── Display ───────────────────────────────────────────────────────────────

  warehouseName(uuid: string | null): string {
    if (!uuid) return this.labels.get('alloc.any');
    return this.warehouses.find(w => w.uuid === uuid)?.name ?? uuid.slice(0, 8);
  }

  kindSeverity(kind: string): 'success' | 'info' | 'warn' | 'secondary' {
    switch (kind) {
      case 'RESERVED': return 'success';
      case 'FIRM':     return 'warn';
      case 'PLANNED':  return 'info';
      default:         return 'secondary';
    }
  }

  statusSeverity(status: string): 'success' | 'info' | 'warn' | 'danger' | 'secondary' {
    switch (status) {
      case 'ACTIVE': case 'OPEN': return 'success';
      case 'CONSUMED': case 'FULFILLED': return 'info';
      case 'RELEASED': return 'secondary';
      case 'CANCELLED': return 'danger';
      default: return 'secondary';
    }
  }

  prioritySeverity(priority: number): 'danger' | 'warn' | 'info' | 'secondary' {
    switch (priority) {
      case 3: return 'danger';
      case 2: return 'warn';
      case 1: return 'info';
      default: return 'secondary';
    }
  }

  private toIsoDate(value: Date | string): string {
    const d = value instanceof Date ? value : new Date(value);
    return new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate())).toISOString();
  }
}
