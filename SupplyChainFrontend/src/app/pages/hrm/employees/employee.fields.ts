import { Field } from '../core/hrm-form.component';
import { ENUMS, Opt, today } from '../core/hrm.shared';

// Contract §3–§5. PUT replaces the whole record, so everything here goes back on save; cnic and ntn: null = keep, "" = clear.

/** The choices of an enum, each named by its label. */
const said = (list: Opt[]): Opt[] => list.map(o => ({ label: `hrv.${o.value}`, value: o.value }));

const addressFields = (prefix: string, title: string): Field[] => [
  { key: `${prefix}Line1`, label: title, maxLength: 200 }, { key: `${prefix}City`, label: 'ef.city', maxLength: 100 }, { key: `${prefix}Province`, label: 'ef.province', maxLength: 100 }, { key: `${prefix}Country`, label: 'ef.country', maxLength: 60 }
];

export const PERSONAL_FIELDS: Field[] = [
  { key: 'firstName', label: 'ef.firstName', required: true, maxLength: 60 }, { key: 'lastName', label: 'ef.lastName', required: true, maxLength: 60 }, { key: 'fatherOrHusbandName', label: 'ef.father', maxLength: 150 },
  { key: 'dateOfBirth', label: 'ef.born', type: 'date' }, { key: 'gender', label: 'ef.gender', type: 'select', options: said(ENUMS.gender) }, { key: 'maritalStatus', label: 'ef.married', type: 'select', options: said(ENUMS.marital) }, { key: 'nationality', label: 'ef.nation', maxLength: 60 },
  { key: 'workEmail', label: 'ef.workEmail', maxLength: 200 }, { key: 'personalEmail', label: 'ef.ownEmail', maxLength: 200 }, { key: 'phone', label: 'ef.phone', maxLength: 30 }, { key: 'mobile', label: 'ef.mobile', maxLength: 30 },
  { key: 'joinDate', label: 'ef.joinedOn', type: 'date' },
  { key: 'userId', label: 'ef.login', type: 'lookup', lookup: 'users', hint: 'ef.loginHint' },
  ...addressFields('current', 'ef.addrNow'), ...addressFields('permanent', 'ef.addrPerm'),
  { key: 'emergencyContacts', label: 'ef.emergency', type: 'rows', rows: [{ key: 'name', label: 'hr.name', required: true, maxLength: 150 }, { key: 'relation', label: 'ef.relation', maxLength: 50 }, { key: 'phone', label: 'ef.phone', maxLength: 30 }] },
  { key: 'notes', label: 'ef.notes', type: 'textarea', maxLength: 2000 }
];

/** New: typed plain. Edit: empty keeps what is stored; the masked value is shown beside the form. */
export const IDENTITY_FIELDS: Field[] = [
  { key: 'cnic', label: 'ef.cnicNo', maxLength: 15, placeholder: '#####-#######-#' }, { key: 'ntn', label: 'ef.ntn', maxLength: 20 }
];

export const HIRE_FIELDS: Field[] = [
  { key: 'status', label: 'hr.status', type: 'select', options: ['Candidate', 'Probation', 'Active'].map(value => ({ label: `staff.${value}`, value })), required: true, def: 'Probation' },
  { key: 'effectiveFrom', label: 'ef.starts', type: 'date', required: true, def: today() },
  { key: 'employmentType', label: 'ef.kind', type: 'select', options: said(ENUMS.employmentType), required: true, def: 'Permanent' },
  { key: 'departmentUuid', label: 'emp.dept', type: 'lookup', lookup: 'departments', required: true }, { key: 'designationUuid', label: 'emp.job', type: 'lookup', lookup: 'designations', required: true }, { key: 'branchUuid', label: 'emp.branch', type: 'lookup', lookup: 'branches', required: true },
  { key: 'gradeUuid', label: 'ef.grade', type: 'lookup', lookup: 'grades' }, { key: 'managerUuid', label: 'emp.boss', type: 'lookup', lookup: 'employees' }, { key: 'shiftUuid', label: 'ef.shift', type: 'lookup', lookup: 'shifts' }, { key: 'costCenterUuid', label: 'ef.cost', type: 'lookup', lookup: 'costCenters' },
  { key: 'probationEndDate', label: 'ef.trialEnd', type: 'date' }, { key: 'contractEndDate', label: 'ef.contractEnd', type: 'date' }, { key: 'noticePeriodDays', label: 'ef.notice', type: 'number', min: 0, step: 1, def: 30 }, { key: 'payrollGroup', label: 'ef.payGroup', maxLength: 30 }
];

export const RECORD_FIELDS: Field[] = [
  ...HIRE_FIELDS.filter(f => f.key !== 'status'),
  { key: 'changeReason', label: 'ef.reason', type: 'select', options: said(ENUMS.changeReason), required: true, def: 'Other' }, { key: 'notes', label: 'ef.notes', type: 'textarea', maxLength: 500 },
  { key: 'costSplits', label: 'ef.split', type: 'rows', rows: [{ key: 'costCenterUuid', label: 'ef.costCenter', type: 'lookup', lookup: 'costCenters', required: true }, { key: 'percent', label: 'ef.percent', type: 'number', required: true, min: 0, max: 100 }],
    check: v => { const list = (v ?? []) as any[]; return list.length && Math.abs(list.reduce((s, r) => s + Number(r.percent || 0), 0) - 100) > 0.001 ? 'ef.splitWrong' : null; } }
];

export const TRANSFER_FIELDS: Field[] = [
  { key: 'effectiveFrom', label: 'ef.starts', type: 'date', required: true, def: today() }, { key: 'departmentUuid', label: 'emp.dept', type: 'lookup', lookup: 'departments' }, { key: 'branchUuid', label: 'emp.branch', type: 'lookup', lookup: 'branches' },
  { key: 'managerUuid', label: 'emp.boss', type: 'lookup', lookup: 'employees' }, { key: 'costCenterUuid', label: 'ef.costCenter', type: 'lookup', lookup: 'costCenters' }, { key: 'notes', label: 'ef.notes', type: 'textarea', maxLength: 500 }
];

export const PROMOTION_FIELDS: Field[] = [
  { key: 'effectiveFrom', label: 'ef.starts', type: 'date', required: true, def: today() }, { key: 'designationUuid', label: 'emp.job', type: 'lookup', lookup: 'designations' }, { key: 'gradeUuid', label: 'ef.grade', type: 'lookup', lookup: 'grades' },
  { key: 'managerUuid', label: 'emp.boss', type: 'lookup', lookup: 'employees' }, { key: 'notes', label: 'ef.notes', type: 'textarea', maxLength: 500 }
];

export const BANK_FIELDS: Field[] = [
  { key: 'bankName', label: 'ef.bank', required: true, maxLength: 100 }, { key: 'branchName', label: 'emp.branch', maxLength: 100 }, { key: 'accountTitle', label: 'ef.accTitle', maxLength: 150 },
  { key: 'accountNumber', label: 'ef.accNo', maxLength: 40, hint: 'ef.keepHint' }, { key: 'iban', label: 'ef.iban', maxLength: 40 },
  { key: 'paymentMethod', label: 'ef.paidBy', type: 'select', options: said(ENUMS.bankMethod), required: true, def: 'Bank' }, { key: 'isPrimary', label: 'ef.main', type: 'bool' }
];

export const DOCUMENT_FIELDS: Field[] = [
  { key: 'documentType', label: 'ef.type', type: 'select', options: said(ENUMS.documentType), required: true, def: 'OTHER' }, { key: 'title', label: 'ef.title', required: true, maxLength: 150 }, { key: 'expiryDate', label: 'ef.expires', type: 'date' }
];

export const STATUS_FIELDS: Field[] = [
  { key: 'status', label: 'ef.newStatus', type: 'select', options: [], required: true },
  { key: 'effectiveDate', label: 'ef.from', type: 'date', def: today(), visible: v => v['status'] === 'Terminated' || v['status'] === 'OnNotice', required: true },
  { key: 'departureReason', label: 'ef.reason', type: 'select', options: said(ENUMS.departure), visible: v => v['status'] === 'Terminated' || v['status'] === 'OnNotice', required: true }
];

/** The flat form values ↔ the API's nested addresses. */
export function employeeToForm(e: any): Record<string, any> {
  const a = (x: any, p: string) => ({ [`${p}Line1`]: x?.line1 ?? null, [`${p}City`]: x?.city ?? null, [`${p}Province`]: x?.province ?? null, [`${p}Country`]: x?.country ?? null });
  return { ...e, ...a(e.currentAddress, 'current'), ...a(e.permanentAddress, 'permanent'), emergencyContacts: e.emergencyContacts ?? [], cnic: null, ntn: null };
}

export function formToEmployee(v: Record<string, any>, previous?: any): Record<string, any> {
  const a = (p: string, old: any) => ({ ...(old ?? {}), line1: v[`${p}Line1`], city: v[`${p}City`], province: v[`${p}Province`], country: v[`${p}Country`] });
  return {
    firstName: v['firstName'], lastName: v['lastName'], fatherOrHusbandName: v['fatherOrHusbandName'], dateOfBirth: v['dateOfBirth'], gender: v['gender'], maritalStatus: v['maritalStatus'], nationality: v['nationality'],
    personalEmail: v['personalEmail'], workEmail: v['workEmail'], phone: v['phone'], mobile: v['mobile'], currentAddress: a('current', previous?.currentAddress), permanentAddress: a('permanent', previous?.permanentAddress),
    emergencyContacts: v['emergencyContacts'], photoAttachmentUuid: previous?.photoAttachmentUuid ?? null, userId: v['userId'] !== undefined ? (v['userId'] ?? null) : (previous?.userId ?? null), joinDate: v['joinDate'], leaveDate: previous?.leaveDate ?? null, departureReason: previous?.departureReason ?? null, notes: v['notes'],
    sourceCandidateUuid: previous?.sourceCandidateUuid ?? null,
    // §3 — null keeps the stored value; the form cannot show these, so empty never clears by accident.
    cnic: v['cnic'] || null, ntn: v['ntn'] || null
  };
}
