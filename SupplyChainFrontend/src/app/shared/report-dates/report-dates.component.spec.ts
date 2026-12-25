import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { ReportDatesComponent } from './report-dates.component';
import { TenantService } from '../../pages/service/tenant.service';

describe('ReportDatesComponent', () => {
  let fixture: ComponentFixture<ReportDatesComponent>;
  let dates: ReportDatesComponent;
  const chips = () => Array.from(fixture.nativeElement.querySelectorAll('.sf-chip') as NodeListOf<HTMLButtonElement>);

  beforeEach(async () => {
    jasmine.clock().install().mockDate(new Date(2026, 11, 25, 9));
    await TestBed.configureTestingModule({
      imports: [ReportDatesComponent], providers: [provideNoopAnimations(), { provide: TenantService, useValue: { tenant: () => null } }]
    }).compileComponents();
    fixture = TestBed.createComponent(ReportDatesComponent);
    dates = fixture.componentInstance;
    fixture.detectChanges();
  });
  afterEach(() => jasmine.clock().uninstall());

  it('starts with all days', () => {
    expect(dates.span).toBe('all');
    expect(chips()[0].classList).toContain('on');
  });

  it('last month is its first day to its last, and the page is told once', () => {
    const changed = jasmine.createSpy();
    dates.changed.subscribe(changed);
    chips()[2].click();
    expect(dates.from).toEqual(new Date(2026, 10, 1));
    expect(dates.to).toEqual(new Date(2026, 10, 30));
    expect(dates.span).toBe('last');
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('two dates of the reader\'s own are no usual span', () => {
    dates.set(new Date(2026, 11, 3), null);
    expect(dates.span).toBeNull();
  });
});
