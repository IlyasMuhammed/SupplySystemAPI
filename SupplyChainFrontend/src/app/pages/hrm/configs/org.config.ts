import { Field } from '../core/hrm-form.component';
import { RecordsConfig } from '../core/hrm-records.component';

// Contract §2 — the org-structure masters (tasks 076, 078; cost centers FD-9).

const code: Field = { key: 'code', label: 'hr.code', required: true, maxLength: 20 };
const name: Field = { key: 'name', label: 'hr.name', required: true, maxLength: 100, full: true };
const MANAGE = ['HRM_ORG_MANAGE'];
const words = { Active: 'hr.inUse', Inactive: 'hr.notInUse' };

export const BRANCHES: RecordsConfig = {
  id: 'branches', crumbs: ['group.staff', 'menu.branches'], title: 'menu.branches', sub: 'branch.sub',
  words,
  listPath: 'hrm/branches', empty: 'branch.empty',
  columns: [
    { key: 'name', label: 'hr.name' }, { key: 'code', label: 'hr.code', kind: 'mono' }, { key: 'city', label: 'branch.city' }, { key: 'address', label: 'branch.address' },
    { key: 'isActive', label: 'hr.status', kind: 'pill', value: r => r.isActive ? 'Active' : 'Inactive' }
  ],
  form: { noun: 'branch.one', createPerm: MANAGE, editPerm: MANAGE, fields: [
    code, name, { key: 'city', label: 'branch.city', maxLength: 100 }, { key: 'address', label: 'branch.address', type: 'textarea', maxLength: 500 }
  ], toBody: v => ({ code: v['code'], name: v['name'], city: v['city'], address: v['address'], warehouseUuid: v['warehouseUuid'] ?? null }) },
  active: { perm: MANAGE }
};

export const COST_CENTERS: RecordsConfig = {
  id: 'cost-centers', crumbs: ['group.staff', 'menu.costCenters'], title: 'menu.costCenters', sub: 'cost.sub',
  words,
  listPath: 'hrm/cost-centers', empty: 'cost.empty',
  columns: [
    { key: 'name', label: 'hr.name', sub: r => r.isPayrollCostCenter ? 'cost.here' : '' }, { key: 'code', label: 'hr.code', kind: 'mono' },
    { key: 'isActive', label: 'hr.status', kind: 'pill', value: r => r.isActive ? 'Active' : 'Inactive' }
  ],
  form: { noun: 'cost.one', createPerm: MANAGE, editPerm: MANAGE, fields: [
    code, name, { key: 'parentUuid', label: 'cost.parent', type: 'lookup', lookup: 'costCenters' }, { key: 'branchUuid', label: 'dept.branch', type: 'lookup', lookup: 'branches' }
  ], toBody: v => ({ code: v['code'], name: v['name'], parentUuid: v['parentUuid'], branchUuid: v['branchUuid'] }) },
  active: { perm: MANAGE }
};

export const DESIGNATIONS: RecordsConfig = {
  id: 'designations', crumbs: ['group.staff', 'menu.designations'], title: 'menu.designations', sub: 'job.sub',
  words,
  listPath: 'hrm/designations', empty: 'job.empty',
  columns: [
    { key: 'name', label: 'hr.name' }, { key: 'code', label: 'hr.code', kind: 'mono' }, { key: 'level', label: 'job.level', kind: 'num' },
    { key: 'isActive', label: 'hr.status', kind: 'pill', value: r => r.isActive ? 'Active' : 'Inactive' }
  ],
  form: { noun: 'job.one', createPerm: MANAGE, editPerm: MANAGE, fields: [
    code, name, { key: 'level', label: 'job.level', type: 'number', required: true, min: 0, step: 1, def: 1 }
  ], toBody: v => ({ code: v['code'], name: v['name'], level: v['level'] }) },
  active: { perm: MANAGE }
};

export const GRADES: RecordsConfig = {
  id: 'grades', crumbs: ['group.staff', 'menu.grades'], title: 'menu.grades', sub: 'grade.sub',
  words,
  listPath: 'hrm/grades', empty: 'grade.empty',
  columns: [
    { key: 'name', label: 'hr.name' }, { key: 'code', label: 'hr.code', kind: 'mono' },
    { key: 'minSalary', label: 'grade.low', kind: 'money', masked: r => r.salaryMasked }, { key: 'maxSalary', label: 'grade.high', kind: 'money', masked: r => r.salaryMasked },
    { key: 'isActive', label: 'hr.status', kind: 'pill', value: r => r.isActive ? 'Active' : 'Inactive' }
  ],
  form: { noun: 'grade.one', createPerm: MANAGE, editPerm: MANAGE, fields: [
    code, name,
    { key: 'minSalary', label: 'grade.low', type: 'number', min: 0, visible: v => !v['salaryMasked'] },
    { key: 'maxSalary', label: 'grade.high', type: 'number', min: 0, visible: v => !v['salaryMasked'], check: (max, v) => max !== null && max !== '' && v['minSalary'] !== null && v['minSalary'] !== '' && Number(max) < Number(v['minSalary']) ? 'grade.wrong' : null }
  ], toBody: v => ({ code: v['code'], name: v['name'], minSalary: v['minSalary'], maxSalary: v['maxSalary'] }) },
  active: { perm: MANAGE }
};
