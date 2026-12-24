import { Component, computed, inject } from '@angular/core';
import { Dashboard } from './dashboard';
import { ShopDashboardComponent } from './shop-dashboard.component';
import { TenantService } from '../service/tenant.service';
import { industryLayout } from '../../layout/industry/industry-layouts';

/** /portal/dashboard: the shop's home page where the industry has one, the general dashboard everywhere else. */
@Component({
    selector: 'app-home',
    standalone: true,
    imports: [Dashboard, ShopDashboardComponent],
    template: `
        @if (tenants.tenant()) {
            @if (layout(); as l) { <app-shop-dashboard [layout]="l"></app-shop-dashboard> } @else { <app-dashboard></app-dashboard> }
        }
    `
})
export class HomeComponent {
    readonly tenants = inject(TenantService);
    readonly layout = computed(() => {
        const tenant = this.tenants.tenant();
        return !tenant || tenant.isSuperAdmin ? null : industryLayout(tenant.enabledFeatureCodes);
    });
}
