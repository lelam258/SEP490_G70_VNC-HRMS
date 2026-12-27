import { Navigate, Route, Routes } from 'react-router-dom';
import AppLayout from '../layouts/AppLayout';
import LoginPage from '../pages/auth/LoginPage';
import ForgotPasswordPage from '../pages/auth/ForgotPasswordPage';
import ResetPasswordPage from '../pages/auth/ResetPasswordPage';
import ChangePasswordPage from '../pages/auth/ChangePasswordPage';
import AccountListPage from '../pages/accounts/AccountListPage';
import AccountCreatePage from '../pages/accounts/AccountCreatePage';
import AccountDetailPage from '../pages/accounts/AccountDetailPage';
import AccountEditPage from '../pages/accounts/AccountEditPage';
import EmployeeListPage from '../pages/employees/EmployeeListPage';
import EmployeeDetailPage from '../pages/employees/EmployeeDetailPage';
import EmployeeEditPage from '../pages/employees/EmployeeEditPage';
import EmployeeDependentsPage from '../pages/employees/EmployeeDependentsPage';
import EmployeeDependentFormPage from '../pages/employees/EmployeeDependentFormPage';
import DepartmentPage from '../pages/departments/DepartmentPage';
import ContractListPage from '../pages/contracts/ContractListPage';
import ContractCreatePage from '../pages/contracts/ContractCreatePage';
import ContractDetailPage from '../pages/contracts/ContractDetailPage';
import ContractEditPage from '../pages/contracts/ContractEditPage';
import CertificateListPage from '../pages/certificates/CertificateListPage';
import CmeRecordListPage from '../pages/cme/CmeRecordListPage';
import ComplianceDashboardPage from '../pages/compliance/ComplianceDashboardPage';
import DashboardPage from '../pages/DashboardPage';
import NotFoundPage from '../pages/NotFoundPage';
import PayrollParameterPage from '../pages/payroll/PayrollParameterPage';
import CompensationPage from '../pages/payroll/CompensationPage';
import PayrollPeriodsPage from '../pages/payroll/PayrollPeriodsPage';
import PayrollPeriodDetailPage from '../pages/payroll/PayrollPeriodDetailPage';
import ProcedureListPage from '../pages/payroll/ProcedureListPage';
import ProcedureDetailPage from '../pages/payroll/ProcedureDetailPage';
import ProcedureFormPage from '../pages/payroll/ProcedureFormPage';
import ProcedureServiceListPage from '../pages/payroll/ProcedureServiceListPage';
import ProcedureServiceDetailPage from '../pages/payroll/ProcedureServiceDetailPage';
import ProcedureMachineListPage from '../pages/payroll/ProcedureMachineListPage';
import MachineSimulatorPage from '../pages/payroll/MachineSimulatorPage';
import CommissionResultsPage from '../pages/payroll/CommissionResultsPage';
import ProfilePage from '../pages/me/ProfilePage';
import MyCertificateListPage from '../pages/me/MyCertificateListPage';
import MyCmeListPage from '../pages/me/MyCmeListPage';
import MyLeaveRequestsPage from '../pages/me/MyLeaveRequestsPage';
import LeaveRequestFormPage from '../pages/me/LeaveRequestFormPage';
import MyLaborPoliciesPage from '../pages/me/MyLaborPoliciesPage';
import MyPayslipsPage from '../pages/me/MyPayslipsPage';
import MyPayrollInquiriesPage from '../pages/me/MyPayrollInquiriesPage';
import PayrollInquiryFormPage from '../pages/me/PayrollInquiryFormPage';
import PayrollInquiryDetailPage from '../pages/me/PayrollInquiryDetailPage';
import PayrollInquiryQueuePage from '../pages/payroll/PayrollInquiryQueuePage';
import PayrollInquiryReviewPage from '../pages/payroll/PayrollInquiryReviewPage';
import PayrollHistoryPage from '../pages/payroll/PayrollHistoryPage';
import LeaveApprovalPage from '../pages/leaves/LeaveApprovalPage';
import ProtectedRoute from './ProtectedRoute';
import SchedulesPage from '../pages/SchedulesPage';
import RoleManagementPage from '../pages/accounts/RoleManagementPage';
import AuditLogPage from '../pages/accounts/AuditLogPage';
import LaborPolicyPage from '../pages/admin/LaborPolicyPage';
import AttendanceRecordListPage from '../pages/attendance/AttendanceRecordListPage';
import AttendanceRecordDetailPage from '../pages/attendance/AttendanceRecordDetailPage';
import ManualAttendanceFormPage from '../pages/attendance/ManualAttendanceFormPage';
import MonthlyAttendancePage from '../pages/attendance/MonthlyAttendancePage';
import AttendanceImportListPage from '../pages/attendance/AttendanceImportListPage';
import AttendanceImportUploadPage from '../pages/attendance/AttendanceImportUploadPage';
import AttendanceImportPreviewPage from '../pages/attendance/AttendanceImportPreviewPage';
import AttendanceDeviceMappingsPage from '../pages/attendance/AttendanceDeviceMappingsPage';
import AttendanceExcuseRequestsPage from '../pages/attendance/AttendanceExcuseRequestsPage';
import OnCallListPage from '../pages/attendance/OnCallListPage';
import OnCallDetailPage from '../pages/attendance/OnCallDetailPage';
import OnCallFormPage from '../pages/attendance/OnCallFormPage';

export default function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      <Route path="/machine-simulator" element={<MachineSimulatorPage />} />
      <Route element={<ProtectedRoute />}>
        <Route element={<AppLayout />}>
          <Route index element={<DashboardPage />} />
          <Route path="/change-password" element={<ChangePasswordPage />} />
          <Route path="/schedules" element={<SchedulesPage />} />
          <Route element={<ProtectedRoute roles={['admin']} />}>
            <Route path="/roles" element={<RoleManagementPage />} />
            <Route path="/audit-logs" element={<AuditLogPage />} />
            <Route path="/accounts" element={<AccountListPage />} />
            <Route path="/accounts/new" element={<AccountCreatePage />} />
            <Route path="/accounts/:id" element={<AccountDetailPage />} />
            <Route path="/accounts/:id/edit" element={<AccountEditPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['hr_staff']} />}>
            <Route path="/attendance/records/new" element={<ManualAttendanceFormPage />} />
            <Route path="/attendance/imports/new" element={<AttendanceImportUploadPage />} />
            <Route path="/attendance/on-call/new" element={<OnCallFormPage />} />
            <Route path="/attendance/on-call/:id/edit" element={<OnCallFormPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['admin', 'hr_manager', 'hr_staff', 'department_head', 'employee']} />}>
            <Route path="/attendance" element={<Navigate to="/attendance/records" replace />} />
            <Route path="/attendance/records" element={<AttendanceRecordListPage />} />
            <Route path="/attendance/records/:id" element={<AttendanceRecordDetailPage />} />
            <Route path="/attendance/on-call" element={<OnCallListPage />} />
            <Route path="/attendance/on-call/:id" element={<OnCallDetailPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['admin', 'hr_manager', 'hr_staff']} />}>
            <Route path="/attendance/device-mappings" element={<AttendanceDeviceMappingsPage />} />
            <Route path="/attendance/imports" element={<AttendanceImportListPage />} />
            <Route path="/attendance/imports/:id/preview" element={<AttendanceImportPreviewPage />} />
            <Route path="/attendance/imports/:id/errors" element={<AttendanceImportPreviewPage errors />} />
          </Route>
          <Route element={<ProtectedRoute roles={['admin', 'hr_manager', 'hr_staff', 'department_head', 'accountant']} />}>
            <Route path="/attendance/monthly" element={<MonthlyAttendancePage />} />
            <Route path="/attendance/history" element={<AuditLogPage history />} />
          </Route>
          <Route element={<ProtectedRoute roles={['admin', 'accountant', 'hr_manager']} />}>
            <Route path="/attendance/excuse-requests" element={<AttendanceExcuseRequestsPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['hr_manager', 'department_head', 'admin']} />}>
            <Route path="/compliance" element={<ComplianceDashboardPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['admin', 'hr_manager']} />}>
            <Route path="/admin/labor-policies" element={<LaborPolicyPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['hr_manager']} />}>
            <Route path="/employees" element={<EmployeeListPage />} />
            <Route path="/employees/:id" element={<EmployeeDetailPage />} />
            <Route path="/employees/:id/edit" element={<EmployeeEditPage />} />
            <Route path="/employees/:id/dependents" element={<EmployeeDependentsPage />} />
            <Route path="/employees/:id/dependents/new" element={<EmployeeDependentFormPage />} />
            <Route path="/employees/:id/dependents/:dependentId/edit" element={<EmployeeDependentFormPage />} />
            <Route path="/departments" element={<DepartmentPage />} />
            <Route path="/contracts" element={<ContractListPage />} />
            <Route path="/contracts/new" element={<ContractCreatePage />} />
            <Route path="/contracts/:id" element={<ContractDetailPage />} />
            <Route path="/contracts/:id/edit" element={<ContractEditPage />} />
            <Route path="/certificates" element={<CertificateListPage />} />
            <Route path="/cme-records" element={<CmeRecordListPage />} />
            <Route path="/organization" element={<Navigate to="/employees" replace />} />
          </Route>
          <Route element={<ProtectedRoute roles={['hr_manager', 'hr_staff', 'accountant', 'department_head', 'employee']} />}>
            <Route path="/procedures" element={<ProcedureListPage />} />
            <Route path="/procedures/:id" element={<ProcedureDetailPage />} />
            <Route path="/me/profile" element={<ProfilePage />} />
            <Route path="/me/certificates" element={<MyCertificateListPage />} />
            <Route path="/me/cme-records" element={<MyCmeListPage />} />
            <Route path="/me/leave-requests" element={<MyLeaveRequestsPage />} />
            <Route path="/me/leave-requests/new" element={<LeaveRequestFormPage />} />
            <Route path="/me/leave-requests/:id/edit" element={<LeaveRequestFormPage />} />
            <Route path="/me/policies" element={<MyLaborPoliciesPage />} />
            <Route path="/me/payslips" element={<MyPayslipsPage />} />
            <Route path="/me/payroll-inquiries" element={<MyPayrollInquiriesPage />} />
            <Route path="/me/payroll-inquiries/new" element={<PayrollInquiryFormPage />} />
            <Route path="/me/payroll-inquiries/:id" element={<PayrollInquiryDetailPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['department_head', 'hr_manager', 'admin']} />}>
            <Route path="/leave-approvals" element={<LeaveApprovalPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['hr_manager', 'department_head', 'employee']} />}>
            <Route path="/procedures/new" element={<ProcedureFormPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['hr_manager', 'department_head', 'employee', 'accountant']} />}>
            <Route path="/procedures/:id/edit" element={<ProcedureFormPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['accountant', 'department_head']} />}>
            <Route path="/payroll/commission-results" element={<CommissionResultsPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['accountant', 'hr_manager']} />}>
            <Route path="/payroll/history" element={<PayrollHistoryPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['admin', 'hr_manager', 'accountant', 'department_head']} />}>
            <Route path="/payroll/procedure-machines" element={<ProcedureMachineListPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={['accountant']} />}>
            <Route path="/payroll/parameters" element={<PayrollParameterPage />} />
            <Route path="/payroll/compensation" element={<CompensationPage />} />
            <Route path="/payroll/periods" element={<PayrollPeriodsPage />} />
            <Route path="/payroll/periods/:month" element={<PayrollPeriodDetailPage />} />
            <Route path="/payroll/inquiries" element={<PayrollInquiryQueuePage />} />
            <Route path="/payroll/inquiries/:id" element={<PayrollInquiryReviewPage />} />
            <Route path="/payroll/procedure-services" element={<ProcedureServiceListPage />} />
            <Route path="/payroll/procedure-services/:id" element={<ProcedureServiceDetailPage />} />
            <Route path="/payroll/procedures" element={<ProcedureListPage />} />
          </Route>
        </Route>
      </Route>
      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  );
}
