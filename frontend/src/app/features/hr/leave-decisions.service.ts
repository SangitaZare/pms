import { Injectable, inject } from '@angular/core';
import { Observable, filter, switchMap } from 'rxjs';
import { LeaveRequest } from '../../core/api.models';
import { LeavesService } from '../../core/leaves.service';
import { ConfirmService } from '../../shared/confirm-dialog.component';
import { formatRange } from '../../shared/dates';

/** Approve, reject and revoke, with the questions HR is asked first. Shared by the dashboard and the approvals screen. */
@Injectable({ providedIn: 'root' })
export class LeaveDecisions {
  private readonly leaves = inject(LeavesService);
  private readonly confirm = inject(ConfirmService);

  private describe(r: LeaveRequest): string {
    return `${r.employeeName}'s ${r.leaveType} for ${formatRange(r.fromDate, r.toDate)}`;
  }

  /** Approves straight away: a comment is optional, so there is nothing to ask. */
  approve(r: LeaveRequest): Observable<LeaveRequest> {
    return this.leaves.approve(r.id);
  }

  /** The reason is required, and the employee will read it. */
  reject(r: LeaveRequest): Observable<LeaveRequest> {
    return this.confirm.ask({
      title: 'Reject this request?',
      message: `${this.describe(r)} will be rejected. ${r.employeeName} is notified with your comment.`,
      confirmLabel: 'Reject', tone: 'danger', inputLabel: 'Comment for the employee', inputRequired: true, inputPlaceholder: 'Project deadline that week'
    }).pipe(filter((text): text is string => text !== null), switchMap(text => this.leaves.reject(r.id, text)));
  }

  /** Cancels approved leave that has not started; the days go back to the balance. */
  revoke(r: LeaveRequest): Observable<LeaveRequest> {
    return this.confirm.ask({
      title: 'Cancel approved leave?',
      message: `${this.describe(r)} will be cancelled and the days returned to ${r.employeeName}'s balance.`,
      confirmLabel: 'Cancel leave', cancelLabel: 'Keep it', tone: 'danger', inputLabel: 'Comment (optional)'
    }).pipe(filter((text): text is string => text !== null), switchMap(text => this.leaves.revoke(r.id, text)));
  }
}
