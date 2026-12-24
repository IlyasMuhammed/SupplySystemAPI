import { Component, ElementRef, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AppMenu } from './app.menu';
import { TenantService } from '../../pages/service/tenant.service';

@Component({
    selector: 'app-sidebar',
    standalone: true,
    imports: [AppMenu, CommonModule],
    template: `
    <div class="layout-sidebar">

        <div class="sidebar-brand">
            <div class="sidebar-brand-icon">
                <i class="pi pi-box"></i>
            </div>
            <div class="sidebar-brand-text">
                <span class="sidebar-brand-name">SCM</span>
                <span class="sidebar-brand-sub" *ngIf="tenantService.tenant() as t; else plainSub">{{ t.orgName }} ({{ t.orgCode }})</span>
                <ng-template #plainSub><span class="sidebar-brand-sub">Supply Chain Management</span></ng-template>
            </div>
        </div>

        <div class="sidebar-nav-header">
            <span class="sidebar-nav-label">Navigation</span>
        </div>

        <app-menu></app-menu>
    </div>`,
    styles: [`
        .sidebar-brand {
            display: flex;
            align-items: center;
            gap: 0.7rem;
            padding: 0.35rem 0.6rem 0.9rem;
            margin-bottom: 0.25rem;
            border-bottom: 1px solid var(--sms-navy-2);
        }

        .sidebar-brand-icon {
            width: 2.15rem;
            height: 2.15rem;
            border-radius: 8px;
            background: var(--sms-nav-active);
            display: flex;
            align-items: center;
            justify-content: center;
            flex-shrink: 0;

            i {
                color: #ffffff;
                font-size: 1rem;
            }
        }

        .sidebar-brand-text {
            display: flex;
            flex-direction: column;
            min-width: 0;
            overflow: hidden;
        }

        .sidebar-brand-name {
            font-size: 1.07rem;
            font-weight: 700;
            color: #ffffff;
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
            letter-spacing: -0.01em;
        }

        .sidebar-brand-sub {
            font-size: 0.78rem;
            color: var(--sms-navy-muted);
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
        }

        .sidebar-nav-header {
            display: none;
        }
    `]
})
export class AppSidebar {
    readonly tenantService = inject(TenantService);
    constructor(public el: ElementRef) {}
}
