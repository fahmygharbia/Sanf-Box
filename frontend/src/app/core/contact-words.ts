/**
 * A contact kind in the operator's words, in one place. The server sends the kind - `Phone`, `WhatsApp`, `Email`, `Username`, `Website`,
 * `Other` - and two screens show it; a second copy of this mapping is how one screen ends up printing `WhatsApp` inside Arabic copy while
 * another prints `واتساب`.
 */
export const contactKindWords = (kind: string): string => {
  switch (kind) {
    case 'Phone':
      return 'تليفون';
    case 'WhatsApp':
      return 'واتساب';
    case 'Email':
      return 'إيميل';
    case 'Username':
      return 'حساب';
    case 'Website':
      return 'موقع';
    default:
      return 'تاني';
  }
};
