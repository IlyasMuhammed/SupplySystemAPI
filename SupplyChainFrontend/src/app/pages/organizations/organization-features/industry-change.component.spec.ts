import { of, throwError } from 'rxjs';
import { IndustryChangeComponent } from './industry-change.component';

const ok = <T>(result: T) => of({ success: true, message: '', result });

describe('IndustryChangeComponent', () => {
  let industries: any;
  let orgs: any;
  let c: IndustryChangeComponent;
  const preview = { organizationId: 'o1', newIndustry: 'PHARMACY', preview: true, added: [{ featureCode: 'MODULE_PHARMACY', featureName: 'Pharmacy' }], skipped: [] };

  beforeEach(() => {
    industries = jasmine.createSpyObj('IndustriesService', ['byCountry', 'list']);
    industries.byCountry.and.returnValue(ok([{ code: 'PHARMACY', name: 'Pharmacy', isActive: true }, { code: 'OLD', name: 'Old', isActive: false }]));
    industries.list.and.returnValue(ok([]));
    orgs = jasmine.createSpyObj('OrganizationsService', ['previewIndustryChange', 'changeIndustry']);
    orgs.previewIndustryChange.and.returnValue(ok(preview));
    orgs.changeIndustry.and.returnValue(ok({ ...preview, preview: false }));
    c = new IndustryChangeComponent(industries, orgs);
    c.orgId = 'o1';
  });

  it('offers the active industries of the organization country', () => {
    c.countryCode = 'PK';
    c.ngOnInit();
    expect(industries.byCountry).toHaveBeenCalledWith('PK');
    expect(c.options).toEqual([{ label: 'Pharmacy', value: 'PHARMACY' }]);
  });

  it('applies only after a preview', () => {
    c.apply();
    expect(orgs.changeIndustry).not.toHaveBeenCalled();

    const changed = jasmine.createSpy('changed');
    c.changed.subscribe(changed);
    c.choose('PHARMACY');
    expect(c.preview!.added.length).toBe(1);
    c.apply();
    expect(orgs.changeIndustry).toHaveBeenCalledWith('o1', 'PHARMACY');
    expect(changed).toHaveBeenCalled();
  });

  it('shows why a change is refused and keeps apply off', () => {
    orgs.previewIndustryChange.and.returnValue(throwError(() => ({ error: { message: 'Not offered in PK.' } })));
    c.choose('OTHER');
    expect(c.error).toBe('Not offered in PK.');
    expect(c.preview).toBeNull();
  });
});
