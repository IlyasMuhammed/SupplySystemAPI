import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { of } from 'rxjs';
import { AttachmentService } from '../../services/attachment.service';
import { InventoryService, ProductListItemModel } from '../../services/inventory.service';
import { ProductVariantPickerComponent } from './product-variant-picker.component';

const product = (name: string) => ({ id: 1, uuid: `u-${name}`, sku: `S-${name}`, name }) as ProductListItemModel;

describe('ProductVariantPickerComponent server search', () => {
    let inventory: jasmine.SpyObj<InventoryService>;
    let picker: ProductVariantPickerComponent;

    beforeEach(() => {
        inventory = jasmine.createSpyObj<InventoryService>('InventoryService', ['getProducts', 'getProductById']);
        inventory.getProducts.and.returnValue(of({ success: true, message: '', result: { data: [product('Zyrtec')] } } as any));
        TestBed.configureTestingModule({
            providers: [{ provide: InventoryService, useValue: inventory }, { provide: AttachmentService, useValue: {} }]
        });
        picker = TestBed.runInInjectionContext(() => new ProductVariantPickerComponent(inventory, TestBed.inject(AttachmentService)));
        picker.products = [product('Aspirin')];
        picker.ngOnChanges({ products: {} as any });
    });

    it('asks the server for what is typed and keeps what it already offered', fakeAsync(() => {
        picker.serverSearch = { activeOnly: true };
        picker.onFilter('zyr');
        tick(300);

        expect(inventory.getProducts).toHaveBeenCalledOnceWith({ activeOnly: true, search: 'zyr', page: 1, pageSize: 50 });
        expect(picker.productOptions.map(o => o.value)).toEqual(['u-Zyrtec', 'u-Aspirin']);
        expect(picker.productOptions[0].terms).toBe('zyr');
    }));

    it('looks up a saved line product that is not in the list, and keeps it when the list arrives', () => {
        inventory.getProductById.and.returnValue(of({ success: true, message: '', result: { variants: [] } } as any));
        picker.serverSearch = { activeOnly: true };
        picker.productUuid = 'u-Zyrtec';
        picker.ngOnChanges({ productUuid: {} as any });

        expect(inventory.getProducts).toHaveBeenCalledOnceWith({ uuid: 'u-Zyrtec', activeOnly: false, page: 1, pageSize: 1 });
        expect(picker.selectedProduct?.name).toBe('Zyrtec');

        picker.products = [product('Aspirin')];
        picker.ngOnChanges({ products: {} as any });
        expect(picker.productOptions.map(o => o.value)).toEqual(['u-Aspirin', 'u-Zyrtec']);
    });

    it('filters only what it was given unless server search is on', fakeAsync(() => {
        picker.onFilter('zyr');
        tick(300);

        expect(inventory.getProducts).not.toHaveBeenCalled();
    }));
});
