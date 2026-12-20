/**
 * A contact kind in the operator's words, in one place. The server sends the kind - `Phone`, `WhatsApp`, `Email`, `Username`, `Website`,
 * `Other` - and two screens show it; a second copy of this mapping is how one screen ends up printing `WhatsApp` inside Arabic copy while
 * another prints `واتساب`.
 */
export const contactKindWords = (kind: string, language: 'ar' | 'en' = 'ar'): string => {
  const english = language === 'en';

  switch (kind) {
    case 'Phone':
      return english ? 'Phone' : 'تليفون';
    case 'WhatsApp':
      return 'WhatsApp';
    case 'Email':
      return english ? 'Email' : 'إيميل';
    case 'Username':
      return english ? 'Account' : 'حساب';
    case 'Website':
      return english ? 'Website' : 'موقع';
    default:
      return english ? 'Other' : 'تاني';
  }
};

/**
 * The words suggested to a supplier, written in the supplier's language rather than the interface's. Whoever is looking at the
 * screen, the message goes to an Egyptian supplier, so it is Arabic either way; the operator can change every word of it before
 * sending, and nothing here sends anything.
 */
export const supplierMessage = (product: string, link: string): string =>
  `مساء الخير، بخصوص ${product}: متاح عندكم الكمية دي؟${link}`;
