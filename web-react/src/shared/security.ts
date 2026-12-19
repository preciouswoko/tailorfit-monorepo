import type { SecurityEventType } from './api/client';

/** Event types worth a warning badge: new device, new country, repeated failures and dormancy. */
export const ALERT_EVENT_TYPES: SecurityEventType[] = [
  'NewDevice',
  'NewCountry',
  'RepeatedFailedSignIns',
  'DormantAlert',
  'PayoutAccountChanged',
  'DeletionRequested',
];

export const SECURITY_EVENT_TYPES: SecurityEventType[] = [
  'SignUp',
  'SignIn',
  'SignInFailed',
  'SignInChallenged',
  'NewDevice',
  'NewCountry',
  'RepeatedFailedSignIns',
  'DeviceRemoved',
  'SignedOutEverywhere',
  'DormantAlert',
  'KycSubmitted',
  'PayoutAccountChanged',
  'DeletionRequested',
  'DeletionCancelled',
];

export function isAlertEvent(type: SecurityEventType): boolean {
  return ALERT_EVENT_TYPES.includes(type);
}

/** OpenStreetMap link for a device-reported location, or null when the event has no coordinates. */
export function locationUrl(latitude: number | null, longitude: number | null): string | null {
  if (latitude == null || longitude == null) return null;
  return `https://www.openstreetmap.org/?mlat=${latitude}&mlon=${longitude}#map=12/${latitude}/${longitude}`;
}
