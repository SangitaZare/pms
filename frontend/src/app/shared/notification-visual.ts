import { NotificationType } from '../core/api.models';
import { IconName } from './icon.component';

export interface NotificationVisual { icon: IconName; bg: string; fg: string; }

/** The icon and tint for each kind of notification, as in the Notifications design. */
export function notificationVisual(type: NotificationType): NotificationVisual {
  switch (type) {
    case 'LeaveApproved': return { icon: 'leaves', bg: '#FEF3C7', fg: '#B45309' };
    case 'LeaveRejected': return { icon: 'calendar', bg: '#FEE2E2', fg: '#B91C1C' };
    case 'LeaveApplied': return { icon: 'leaves', bg: '#E0E7FF', fg: '#4338CA' };
    case 'LeaveCancelledByEmployee':
    case 'LeaveCancelledByHr': return { icon: 'calendar', bg: '#F1F5F9', fg: '#475569' };
    case 'CorrectionRequested': return { icon: 'edit', bg: '#FEF3C7', fg: '#B45309' };
    case 'CorrectionApproved': return { icon: 'edit', bg: '#DCFCE7', fg: '#15803D' };
    case 'CorrectionRejected': return { icon: 'edit', bg: '#FEE2E2', fg: '#B91C1C' };
    case 'Announcement': return { icon: 'megaphone', bg: '#F3E8FF', fg: '#7E22CE' };
    case 'CalendarItemAdded': return { icon: 'calendar', bg: '#DBEAFE', fg: '#1D4ED8' };
    case 'AttendanceCorrected':
    case 'MissedCheckout': return { icon: 'clock', bg: '#F1F5F9', fg: '#475569' };
  }
}
