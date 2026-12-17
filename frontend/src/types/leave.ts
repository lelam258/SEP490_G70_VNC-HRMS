export interface LeaveType {
  code: string;
  name: string;
  description?: string | null;
  isPaid?: boolean;
}

export interface LeaveRequestSummary {
  requestId: string;
  leaveType: string;
  leaveTypeName: string;
  policyRuleId?: string | null;
  policySubCode?: string | null;
  policyRuleName?: string | null;
  halfDaySession?: 'full' | 'morning' | 'afternoon' | null;
  eventDate?: string | null;
  payerTypeSnapshot?: 'employer' | 'social_insurance' | 'unpaid' | null;
  startDate: string;
  endDate: string;
  totalDays: number;
  reason: string | null;
  attachmentUrl: string | null;
  status: 'pending' | 'approved' | 'rejected' | 'withdrawn';
  createdAt: string | null;
}

export interface LeaveRequestDetail extends LeaveRequestSummary {
  approvedByName: string | null;
  approvedAt: string | null;
  rejectedReason: string | null;
  updatedAt: string | null;
}

export interface CreateLeaveRequestInput {
  leaveType: string;
  policyRuleId?: string | null;
  halfDaySession?: 'full' | 'morning' | 'afternoon';
  eventDate?: string | null;
  startDate: string;
  endDate: string;
  reason: string;
  attachment?: File | null;
}

export interface UpdateLeaveRequestInput extends CreateLeaveRequestInput {
  /** Drop the current attachment when no new file is chosen. */
  removeAttachment?: boolean;
}
