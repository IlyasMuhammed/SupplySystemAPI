import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { ReactiveFormsModule, FormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { DialogModule } from 'primeng/dialog';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { DividerModule } from 'primeng/divider';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { CheckboxModule } from 'primeng/checkbox';
import { DropdownModule } from 'primeng/dropdown';
import { MessageService, ConfirmationService } from 'primeng/api';
import { MessageModule } from 'primeng/message';
import {
  InventoryService,
  CategoryModel,
  SubCategoryModel,
  CategoryDeleteConflictResult,
  SubCategoryDeleteConflictResult
} from '../../../services/inventory.service';
import { ProductCatalogService, inTreeOrder } from '../../../services/product-catalog.service';
import { FLOW } from '../../../shared/flow';
import { LabelPipe, Labels } from '../../../layout/labels/labels';

@Component({
  selector: 'app-category-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, ReactiveFormsModule, FormsModule,
    ButtonModule, InputTextModule, TextareaModule, DialogModule,
    TableModule, TagModule, ToastModule, TooltipModule, DividerModule,
    ConfirmDialogModule, MessageModule, CheckboxModule, DropdownModule,
    LabelPipe, ...FLOW
  ],
  templateUrl: './category-list.component.html',
  styleUrls: ['./category-list.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class CategoryListComponent implements OnInit {
  private readonly labels = inject(Labels);
  categories: CategoryModel[] = [];
  isLoading = false;

  // ── Create category ───────────────────────────────────────────────────────
  showCreateCategoryDialog = false;
  isSavingCategory = false;
  categoryForm!: FormGroup;
  duplicateCategoryName = false;
  duplicateCategoryCode = false;
  /** The standard categories of the organization's industry, children after their parents. */
  standardOptions: { label: string; value: number; code: string; name: string }[] = [];
  standardId: number | null = null;

  // ── Edit category ─────────────────────────────────────────────────────────
  showEditCategoryDialog = false;
  isUpdatingCategory = false;
  editCategoryForm!: FormGroup;
  editingCategory: CategoryModel | null = null;

  // ── Delete / deactivate category ──────────────────────────────────────────
  showDeactivateDialog = false;
  isDeactivating = false;
  deactivatingCategory: CategoryModel | null = null;
  deleteConflict: CategoryDeleteConflictResult | null = null;

  // ── Delete / deactivate sub-category ─────────────────────────────────────
  showDeactivateSubDialog = false;
  isDeactivatingSub = false;
  deactivatingSubCategory: SubCategoryModel | null = null;
  deleteSubConflict: SubCategoryDeleteConflictResult | null = null;

  // ── Create sub-category ───────────────────────────────────────────────────
  showSubCategoryDialog = false;
  isSavingSubCategory = false;
  subCategoryForm!: FormGroup;
  selectedCategory: CategoryModel | null = null;
  duplicateSubCategoryName = false;
  duplicateSubCategoryCode = false;

  // ── Edit sub-category ─────────────────────────────────────────────────────
  showEditSubCategoryDialog = false;
  isUpdatingSubCategory = false;
  editSubCategoryForm!: FormGroup;
  editingSubCategory: SubCategoryModel | null = null;
  editingSubCategoryParent: CategoryModel | null = null;

  expandedRows: { [key: string]: boolean } = {};

  get categoryDropdownOptions(): { label: string; value: number }[] {
    return this.categories.map(c => ({ label: c.name, value: c.id }));
  }

  constructor(
    private inventoryService: InventoryService,
    private catalog: ProductCatalogService,
    private fb: FormBuilder,
    private messageService: MessageService,
    private confirmationService: ConfirmationService
  ) {}

  ngOnInit(): void {
    this.categoryForm = this.fb.group({
      name:        ['', [Validators.required, Validators.maxLength(100)]],
      code:        ['', [Validators.required, Validators.maxLength(20)]],
      description: ['', Validators.maxLength(500)]
    });
    this.editCategoryForm = this.fb.group({
      name:        ['', [Validators.required, Validators.maxLength(100)]],
      description: ['', Validators.maxLength(500)],
      isActive:    [true]
    });
    this.subCategoryForm = this.fb.group({
      name:        ['', [Validators.required, Validators.maxLength(100)]],
      code:        ['', [Validators.required, Validators.maxLength(20)]],
      description: ['', Validators.maxLength(500)]
    });
    this.editSubCategoryForm = this.fb.group({
      name:        ['', [Validators.required, Validators.maxLength(100)]],
      categoryId:  [null, Validators.required],
      description: ['', Validators.maxLength(500)],
      isActive:    [true]
    });
    this.load();
  }

  load(): void {
    this.isLoading = true;
    this.inventoryService.getCategories().subscribe({
      next: res => {
        this.isLoading = false;
        this.categories = res?.result ?? [];
      },
      error: () => {
        this.isLoading = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('list.failed') });
      }
    });
  }

  // ── Create category ───────────────────────────────────────────────────────

  openAddCategory(): void {
    this.categoryForm.reset({ name: '', code: '', description: '' });
    this.duplicateCategoryName = false;
    this.duplicateCategoryCode = false;
    this.standardId = null;
    this.showCreateCategoryDialog = true;
    this.loadStandard();
  }

  private loadStandard(): void {
    if (this.standardOptions.length) return;
    this.catalog.categories().subscribe({
      next: r => this.standardOptions = inTreeOrder(r?.result ?? []).map(c => ({
        label: (c.depth ? '— ' : '') + c.categoryName, value: c.id, code: c.categoryCode, name: c.categoryName })),
      error: () => this.standardOptions = []
    });
  }

  /** A standard category fills in the name and code; either can still be changed, the link stays. */
  pickStandard(id: number | null): void {
    this.standardId = id;
    const s = this.standardOptions.find(o => o.value === id);
    if (!s) return;
    this.categoryForm.patchValue({ name: s.name, code: s.code.slice(0, 20) });
    this.checkDuplicateCategoryName();
    this.checkDuplicateCategoryCode();
  }

  saveCategory(): void {
    if (this.categoryForm.invalid) { this.categoryForm.markAllAsTouched(); return; }
    this.checkDuplicateCategoryName();
    this.checkDuplicateCategoryCode();
    if (this.duplicateCategoryName) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('cats.twice'), detail: this.labels.get('cats.sameName') });
      return;
    }
    if (this.duplicateCategoryCode) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('cats.twice'), detail: this.labels.get('cats.sameCode') });
      return;
    }
    this.isSavingCategory = true;
    const v = this.categoryForm.value;
    this.inventoryService.createCategory({
      name: v.name,
      code: v.code.toUpperCase(),
      description: v.description || undefined,
      catalogCategoryId: this.standardId ?? undefined
    }).subscribe({
      next: (res) => {
        this.isSavingCategory = false;
        if (res.success) {
          this.showCreateCategoryDialog = false;
          this.messageService.add({ severity: 'success', summary: this.labels.get('list.saved'), detail: this.labels.get('list.savedText', { name: v.name }) });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notSaved') });
        }
      },
      error: (err) => {
        this.isSavingCategory = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message ?? this.labels.get('list.notSaved') });
      }
    });
  }

  // ── Edit category ─────────────────────────────────────────────────────────

  openEditCategory(cat: CategoryModel): void {
    this.editingCategory = cat;
    this.editCategoryForm.reset({
      name:        cat.name,
      description: cat.description || '',
      isActive:    cat.isActive
    });
    this.showEditCategoryDialog = true;
  }

  saveEditCategory(): void {
    if (this.editCategoryForm.invalid || !this.editingCategory) { this.editCategoryForm.markAllAsTouched(); return; }
    this.isUpdatingCategory = true;
    const v = this.editCategoryForm.value;
    this.inventoryService.updateCategory(this.editingCategory.id, {
      name:        v.name,
      description: v.description || undefined,
      isActive:    v.isActive ?? true
    }).subscribe({
      next: (res) => {
        this.isUpdatingCategory = false;
        if (res.success) {
          this.showEditCategoryDialog = false;
          this.messageService.add({ severity: 'success', summary: this.labels.get('list.saved'), detail: this.labels.get('list.savedText', { name: v.name }) });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notSaved') });
        }
      },
      error: (err) => {
        this.isUpdatingCategory = false;
        const msg = err?.error?.message ?? this.labels.get('list.notSaved');
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: msg });
      }
    });
  }

  // ── Delete / deactivate category ──────────────────────────────────────────

  confirmDeleteCategory(cat: CategoryModel): void {
    this.confirmationService.confirm({
      message: this.labels.get('cats.deleteText', { name: `<strong>${cat.name}</strong>` }),
      header: this.labels.get('cats.deleteTitle'),
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: this.labels.get('list.delete'),
      acceptButtonStyleClass: 'p-button-danger',
      rejectLabel: this.labels.get('common.cancel'),
      rejectButtonStyleClass: 'p-button-text',
      accept: () => {
        this.inventoryService.deleteCategory(cat.id).subscribe({
          next: (res) => {
            if (res.success) {
              this.messageService.add({ severity: 'success', summary: this.labels.get('list.deleted'), detail: this.labels.get('list.deletedText', { name: cat.name }) });
              this.load();
            } else {
              this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notDeleted') });
            }
          },
          error: (err) => {
            if (err.status === 409) {
              this.deactivatingCategory = cat;
              this.deleteConflict = err.error?.result ?? { referencedProductCount: 0, referencedSubCategoryCount: 0 };
              this.showDeactivateDialog = true;
            } else {
              this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message ?? this.labels.get('list.notDeleted') });
            }
          }
        });
      }
    });
  }

  deactivateCategory(): void {
    if (!this.deactivatingCategory) return;
    this.isDeactivating = true;
    this.inventoryService.deactivateCategory(this.deactivatingCategory.id).subscribe({
      next: (res) => {
        this.isDeactivating = false;
        if (res.success) {
          this.showDeactivateDialog = false;
          this.messageService.add({ severity: 'success', summary: this.labels.get('list.done'), detail: this.labels.get('list.nowInactive', { name: this.deactivatingCategory!.name }) });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notInactive') });
        }
      },
      error: (err) => {
        this.isDeactivating = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message ?? this.labels.get('list.notInactive') });
      }
    });
  }

  // ── Create sub-category ───────────────────────────────────────────────────

  openAddSubCategory(cat: CategoryModel): void {
    this.selectedCategory = cat;
    this.subCategoryForm.reset({ name: '', code: '', description: '' });
    this.duplicateSubCategoryName = false;
    this.duplicateSubCategoryCode = false;
    this.showSubCategoryDialog = true;
  }

  saveSubCategory(): void {
    if (this.subCategoryForm.invalid || !this.selectedCategory) { this.subCategoryForm.markAllAsTouched(); return; }
    this.checkDuplicateSubCategoryName();
    this.checkDuplicateSubCategoryCode();
    if (this.duplicateSubCategoryName) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('cats.twice'), detail: this.labels.get('cats.subSameName') });
      return;
    }
    if (this.duplicateSubCategoryCode) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('cats.twice'), detail: this.labels.get('cats.subSameCode') });
      return;
    }
    this.isSavingSubCategory = true;
    const v = this.subCategoryForm.value;
    this.inventoryService.createSubCategory(this.selectedCategory.id, {
      name: v.name,
      code: v.code.toUpperCase(),
      description: v.description || undefined
    }).subscribe({
      next: (res) => {
        this.isSavingSubCategory = false;
        if (res.success) {
          this.showSubCategoryDialog = false;
          this.messageService.add({ severity: 'success', summary: this.labels.get('list.saved'), detail: this.labels.get('list.savedText', { name: v.name }) });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notSaved') });
        }
      },
      error: (err) => {
        this.isSavingSubCategory = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message ?? this.labels.get('list.notSaved') });
      }
    });
  }

  // ── Edit sub-category ─────────────────────────────────────────────────────

  openEditSubCategory(cat: CategoryModel, sub: SubCategoryModel): void {
    this.editingSubCategoryParent = cat;
    this.editingSubCategory = sub;
    this.editSubCategoryForm.reset({
      name:        sub.name,
      categoryId:  cat.id,
      description: sub.description || '',
      isActive:    sub.isActive
    });
    this.showEditSubCategoryDialog = true;
  }

  saveEditSubCategory(): void {
    if (this.editSubCategoryForm.invalid || !this.editingSubCategory) {
      this.editSubCategoryForm.markAllAsTouched(); return;
    }
    this.isUpdatingSubCategory = true;
    const v = this.editSubCategoryForm.value;
    this.inventoryService.updateSubCategory(this.editingSubCategory.id, {
      name:        v.name,
      categoryId:  v.categoryId,
      description: v.description || undefined,
      isActive:    v.isActive ?? true
    }).subscribe({
      next: (res) => {
        this.isUpdatingSubCategory = false;
        if (res.success) {
          this.showEditSubCategoryDialog = false;
          this.messageService.add({ severity: 'success', summary: this.labels.get('list.saved'), detail: this.labels.get('list.savedText', { name: v.name }) });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notSaved') });
        }
      },
      error: (err) => {
        this.isUpdatingSubCategory = false;
        const msg = err?.error?.message ?? this.labels.get('list.notSaved');
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: msg });
      }
    });
  }

  // ── Delete sub-category ───────────────────────────────────────────────────

  confirmDeleteSubCategory(cat: CategoryModel, sub: SubCategoryModel): void {
    this.confirmationService.confirm({
      message: this.labels.get('cats.deleteText', { name: `<strong>${sub.name}</strong>` }),
      header: this.labels.get('cats.deleteSubTitle'),
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: this.labels.get('list.delete'),
      acceptButtonStyleClass: 'p-button-danger',
      rejectLabel: this.labels.get('common.cancel'),
      rejectButtonStyleClass: 'p-button-text',
      accept: () => {
        this.inventoryService.deleteSubCategory(sub.id).subscribe({
          next: (res) => {
            if (res.success) {
              this.messageService.add({ severity: 'success', summary: this.labels.get('list.deleted'), detail: this.labels.get('list.deletedText', { name: sub.name }) });
              this.load();
            } else {
              this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notDeleted') });
            }
          },
          error: (err) => {
            if (err.status === 409) {
              this.deactivatingSubCategory = sub;
              this.deleteSubConflict = err.error?.result ?? { referencedProductCount: 0 };
              this.showDeactivateSubDialog = true;
            } else {
              this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message ?? this.labels.get('list.notDeleted') });
            }
          }
        });
      }
    });
  }

  deactivateSubCategory(): void {
    if (!this.deactivatingSubCategory) return;
    this.isDeactivatingSub = true;
    this.inventoryService.deactivateSubCategory(this.deactivatingSubCategory.id).subscribe({
      next: (res) => {
        this.isDeactivatingSub = false;
        if (res.success) {
          this.showDeactivateSubDialog = false;
          this.messageService.add({ severity: 'success', summary: this.labels.get('list.done'), detail: this.labels.get('list.nowInactive', { name: this.deactivatingSubCategory!.name }) });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notInactive') });
        }
      },
      error: (err) => {
        this.isDeactivatingSub = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message ?? this.labels.get('list.notInactive') });
      }
    });
  }

  // ── Duplicate checks ──────────────────────────────────────────────────────

  checkDuplicateCategoryName(): void {
    const name = (this.categoryForm.value.name || '').trim().toLowerCase();
    this.duplicateCategoryName = !!name && this.categories.some(c => c.name.trim().toLowerCase() === name);
  }

  checkDuplicateCategoryCode(): void {
    const code = (this.categoryForm.value.code || '').trim().toUpperCase();
    this.duplicateCategoryCode = !!code && this.categories.some(c => (c.code || '').trim().toUpperCase() === code);
  }

  checkDuplicateSubCategoryName(): void {
    const name = (this.subCategoryForm.value.name || '').trim().toLowerCase();
    const subs = this.selectedCategory?.subCategories ?? [];
    this.duplicateSubCategoryName = !!name && subs.some(s => s.name.trim().toLowerCase() === name);
  }

  checkDuplicateSubCategoryCode(): void {
    const code = (this.subCategoryForm.value.code || '').trim().toUpperCase();
    const subs = this.selectedCategory?.subCategories ?? [];
    this.duplicateSubCategoryCode = !!code && subs.some(s => (s.code || '').trim().toUpperCase() === code);
  }
}
