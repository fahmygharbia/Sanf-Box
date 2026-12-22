import { Injectable, computed, effect, signal } from '@angular/core';

import { setFormatLanguage } from './format';

/** The two languages the product ships in. Arabic is the default; English is a switch, not a build. */
export type Language = 'ar' | 'en';

/**
 * The strings the shell itself needs, in both languages. A key that is missing here falls back to the Arabic entry rather than
 * to the key, because a screen with a raw key in it is worse than a screen in the wrong language.
 */
const STRINGS: Record<string, { ar: string; en: string }> = {
  'nav.extract': { ar: 'استخراج المنتجات', en: 'Extract products' },
  'nav.results': { ar: 'النتائج', en: 'Results' },
  'nav.suppliers': { ar: 'الموردين', en: 'Suppliers' },
  'nav.directory': { ar: 'الدليل', en: 'Directory' },
  'nav.adminSuppliers': { ar: 'موردين الإدارة', en: 'Admin suppliers' },
  'nav.import': { ar: 'استيراد', en: 'Import' },
  'nav.package': { ar: 'الباقة', en: 'Package' },
  'nav.orders': { ar: 'الطلبات', en: 'Orders' },
  'nav.jobs': { ar: 'المهام', en: 'Jobs' },
  'nav.review': { ar: 'طابور المراجعة', en: 'Review queue' },
  'nav.cache': { ar: 'الكاش', en: 'Cache' },
  'nav.access': { ar: 'الصلاحيات', en: 'Access' },
  'nav.keys': { ar: 'المفاتيح', en: 'Keys' },
  'nav.email': { ar: 'الإيميل', en: 'Email' },
  'nav.settings': { ar: 'الإعدادات', en: 'Settings' },
  'group.suppliers': { ar: 'الموردون والمصادر', en: 'Suppliers and sources' },
  'group.work': { ar: 'المهام والكاش', en: 'Work and cache' },
  'group.people': { ar: 'العملاء والصلاحيات', en: 'People and access' },
  'group.system': { ar: 'النظام', en: 'System' },
  'header.tag': { ar: 'ملف المنتجات من قناة أو متجر', en: 'A product file from a channel or a store' },
  'header.lightMode': { ar: 'الوضع الفاتح', en: 'Light mode' },
  'header.darkMode': { ar: 'الوضع الغامق', en: 'Dark mode' },
  'header.signOut': { ar: 'خروج', en: 'Sign out' },
  'header.switchLanguage': { ar: 'English', en: 'العربية' },

  'shell.workspace': { ar: 'مساحة العمل', en: 'Workspace' },
  'shell.adminArea': { ar: 'الإدارة', en: 'Administration' },

  'tab.package': { ar: 'الباقة', en: 'Package' },
  'tab.results': { ar: 'نتايج الاستخراج', en: 'Extraction results' },
  'tab.suppliers': { ar: 'الموردين', en: 'Suppliers' },
  'tab.login': { ar: 'دخول', en: 'Sign in' },
  'tab.forgot': { ar: 'نسيت كلمة المرور', en: 'Forgot password' },
  'tab.reset': { ar: 'كلمة مرور جديدة', en: 'New password' },
  'tab.order': { ar: 'أوردرك', en: 'Your order' },
  'tab.admin': { ar: 'الإدارة', en: 'Administration' },
  'tab.directory': { ar: 'الدليل', en: 'Directory' },
  'tab.adminSuppliers': { ar: 'موردين الإدارة', en: 'Admin suppliers' },
  'tab.access': { ar: 'الصلاحيات', en: 'Access' },
  'tab.email': { ar: 'الإيميل', en: 'Email' },
  'tab.emailTemplate': { ar: 'قالب الإيميل', en: 'Email template' },
  'tab.jobs': { ar: 'المهام', en: 'Jobs' },
  'tab.cache': { ar: 'الكاش', en: 'Cache' },
  'tab.review': { ar: 'طابور المراجعة', en: 'Review queue' },
  'tab.orders': { ar: 'الطلبات', en: 'Orders' },
  'tab.settings': { ar: 'الإعدادات', en: 'Settings' },
  'tab.import': { ar: 'استيراد', en: 'Import' },

  'adminSuppliers.title': { ar: 'الموردين', en: 'Suppliers' },
  'adminSuppliers.intro': {
    ar: 'الأدمن بس هو اللي بيضيف ويعدل ويشيل. مفيش مورد بيتحفظ لوحده لما حد يفتح قناة أو يدوّر — الإضافة من هنا بس.',
    en: 'Only an admin adds, edits and removes. No supplier is saved by itself when somebody opens a channel or searches - adding happens here only.',
  },
  'adminSuppliers.add': { ar: 'ضيف مورد', en: 'Add a supplier' },
  'adminSuppliers.empty': { ar: 'مفيش موردين لسه. ضيف أول واحد من الزرار اللي فوق.', en: 'There are no suppliers yet. Add the first one from the button above.' },
  'adminSuppliers.colSupplier': { ar: 'المورد', en: 'Supplier' },
  'adminSuppliers.colKind': { ar: 'النوع', en: 'Kind' },
  'adminSuppliers.colTags': { ar: 'التصنيفات', en: 'Categories' },
  'adminSuppliers.colAdded': { ar: 'اتضاف', en: 'Added' },
  'adminSuppliers.colActions': { ar: 'إجراءات', en: 'Actions' },
  'adminSuppliers.kindChannel': { ar: 'قناة تلجرام', en: 'Telegram channel' },
  'adminSuppliers.kindWebsite': { ar: 'موقع', en: 'Website' },
  'adminSuppliers.addedOn': { ar: 'اتضاف {date}', en: 'added {date}' },
  'adminSuppliers.edit': { ar: 'عدّل', en: 'Edit' },
  'adminSuppliers.contacts': { ar: 'جهات الاتصال', en: 'Contacts' },
  'adminSuppliers.remove': { ar: 'شيل', en: 'Remove' },
  'adminSuppliers.editTitle': { ar: 'عدّل المورد', en: 'Edit the supplier' },
  'adminSuppliers.addTitle': { ar: 'ضيف مورد جديد', en: 'Add a new supplier' },
  'adminSuppliers.kind': { ar: 'النوع', en: 'Kind' },
  'adminSuppliers.titleLabel': { ar: 'العنوان', en: 'Title' },
  'adminSuppliers.titlePlaceholder': { ar: 'اسم المورد زي ما هو معروف', en: 'The supplier name as it is known' },
  'adminSuppliers.link': { ar: 'اللينك', en: 'Link' },
  'adminSuppliers.tags': { ar: 'التصنيفات', en: 'Categories' },
  'adminSuppliers.tagsPlaceholder': { ar: 'مثال: قماش، ملابس جاهزة', en: 'For example: fabric, ready-made clothes' },
  'adminSuppliers.tagsHint': { ar: 'افصل بين التصنيفات بفاصلة. التصنيف هو اللي بيطلّع المورد في البحث.', en: 'Separate the categories with a comma. The category is what brings the supplier up in a search.' },
  'adminSuppliers.save': { ar: 'احفظ', en: 'Save' },
  'adminSuppliers.addSave': { ar: 'ضيف المورد', en: 'Add the supplier' },
  'adminSuppliers.leaveIt': { ar: 'سيبها', en: 'Leave it' },
  'adminSuppliers.removeTitle': { ar: 'تشيل مورد {title}؟', en: 'Remove the supplier {title}?' },
  'adminSuppliers.removeBody': {
    ar: 'هيختفي من قائمة الموردين عند كل اللي بيدوروا. القناة نفسها مش بتتأثر، إحنا بنشيلها من القائمة بس وتقدر تضيفها تاني في أي وقت.',
    en: 'It disappears from the supplier list for everyone searching. The channel itself is untouched - it is taken off the list only, and you can add it again at any time.',
  },
  'adminSuppliers.removeConfirm': { ar: 'شيل المورد', en: 'Remove the supplier' },
  'adminSuppliers.contactsTitle': { ar: 'جهات الاتصال — {title}', en: 'Contacts — {title}' },
  'adminSuppliers.contactKind': { ar: 'النوع', en: 'Kind' },
  'adminSuppliers.kindWhatsApp': { ar: 'واتساب', en: 'WhatsApp' },
  'adminSuppliers.kindPhone': { ar: 'تليفون', en: 'Phone' },
  'adminSuppliers.kindEmail': { ar: 'إيميل', en: 'Email' },
  'adminSuppliers.kindUsername': { ar: 'حساب', en: 'Account' },
  'adminSuppliers.kindOther': { ar: 'تاني', en: 'Other' },
  'adminSuppliers.contactValue': { ar: 'جهة الاتصال', en: 'The contact' },
  'adminSuppliers.recordContact': { ar: 'سجّل جهة الاتصال', en: 'Record the contact' },
  'adminSuppliers.readingContacts': { ar: 'بنقرا جهات الاتصال…', en: 'Reading the contacts…' },
  'adminSuppliers.neverRead': {
    ar: 'المورد ده لسه ماتقراش، ومفيش حد سجل جهة اتصال بإيده. أول قراءة لصفحته هتسجل اللي هي بتطبعه.',
    en: 'This supplier has not been read yet, and nobody has recorded a contact by hand. The first read of its page records what the page publishes.',
  },
  'adminSuppliers.readNone': { ar: 'آخر قراءة لصفحة المورد مالقيتش جهة اتصال. مفيش حاجة مخترعة هنا.', en: 'The last read of the supplier page found no contact. Nothing is invented here.' },
  'adminSuppliers.open': { ar: 'افتح', en: 'Open' },
  'adminSuppliers.copyMessage': { ar: 'انسخ الرسالة', en: 'Copy the message' },
  'adminSuppliers.copied': { ar: 'اتنسخت', en: 'Copied' },
  'adminSuppliers.messageReady': { ar: 'الرسالة جاهزة للنسخ، ومفيش حاجة بتتبعت من هنا.', en: 'The message is ready to copy, and nothing is sent from here.' },
  'adminSuppliers.close': { ar: 'اقفل', en: 'Close' },
  'adminSuppliers.originTyped': { ar: 'من إيدك', en: 'typed by hand' },
  'adminSuppliers.originPage': { ar: 'من الصفحة', en: 'from the page' },
  'adminSuppliers.readFailed': { ar: 'مقدرتش أقرأ الموردين.', en: 'I could not read the suppliers.' },
  'adminSuppliers.titleRequired': { ar: 'اكتب عنوان للمورد.', en: 'Give the supplier a title.' },
  'adminSuppliers.saved': { ar: 'المورد اتعدل.', en: 'The supplier was saved.' },
  'adminSuppliers.added': { ar: 'المورد اتضاف.', en: 'The supplier was added.' },
  'adminSuppliers.saveFailed': { ar: 'المورد ماتحفظش.', en: 'The supplier was not saved.' },
  'adminSuppliers.contactsFailed': { ar: 'مقدرتش أقرأ جهات الاتصال.', en: 'I could not read the contacts.' },
  'adminSuppliers.contactRequired': { ar: 'اكتب جهة الاتصال الأول.', en: 'Write the contact first.' },
  'adminSuppliers.contactFailed': { ar: 'جهة الاتصال ماتحفظتش.', en: 'The contact was not saved.' },
  'adminSuppliers.removed': { ar: 'المورد اتشال من القائمة.', en: 'The supplier was taken off the list.' },
  'adminSuppliers.removeFailed': { ar: 'المورد ماتشالش.', en: 'The supplier was not removed.' },
  'import.title': {
    ar: 'استيراد',
    en: 'Import',
  },
  'import.intro': {
    ar: 'تلات طرق تدخل بيها منتجات: ملف عندك، منتج بتكتبه، أو دفعة صور. كل واحدة في تاب لوحدها، ومفيش حاجة بتتحفظ غير لما تقول.',
    en: 'Three ways to bring products in: a file you already have, a product you type, or a batch of pictures. Each has its own tab, and nothing is saved until you say so.',
  },
  'import.waysAria': {
    ar: 'طرق الاستيراد',
    en: 'Ways of importing',
  },
  'import.tabFile': {
    ar: 'ملف',
    en: 'File',
  },
  'import.tabProduct': {
    ar: 'منتج بإيدك',
    en: 'Type a product',
  },
  'import.tabPictures': {
    ar: 'دفعة صور',
    en: 'Picture batch',
  },
  'import.supplier': {
    ar: 'المورد',
    en: 'Supplier',
  },
  'import.file': {
    ar: 'الملف',
    en: 'File',
  },
  'import.chooseFile': {
    ar: 'اختار ملف',
    en: 'Choose a file',
  },
  'import.noFileChosen': {
    ar: 'مافيش ملف مختار',
    en: 'No file chosen',
  },
  'import.readingFile': {
    ar: 'بنقرا الملف…',
    en: 'Reading the file…',
  },
  'import.preview': {
    ar: 'اعرض قبل الحفظ',
    en: 'Preview before saving',
  },
  'import.saving': {
    ar: 'بنحفظ…',
    en: 'Saving…',
  },
  'import.save': {
    ar: 'احفظ',
    en: 'Save',
  },
  'import.alreadyImported': {
    ar: 'الملف ده اتستورد قبل كده بنفس المحتوى، فالنتيجة اللي تحت هي اللي اتسجلت وقتها.',
    en: 'This file was imported before with the same content, so the result below is what was recorded then.',
  },
  'import.willSave': {
    ar: 'هيتحفظ',
    en: 'Will be saved',
  },
  'import.serverRowRefusal': {
    ar: 'الخادم رفض الصف ({code}).',
    en: 'The server refused this row ({code}).',
  },
  'import.serverRefusal': {
    ar: 'الخادم رفض الملف ({code}).',
    en: 'The server refused the file ({code}).',
  },
  'import.rowOne': {
    ar: 'صف واحد',
    en: '1 row',
  },
  'import.pictureOneChosen': {
    ar: 'صورة واحدة مختارة',
    en: '1 picture chosen',
  },
  'import.rows': {
    ar: '{count} صف',
    en: '{count} rows',
  },
  'import.willNotSave': {
    ar: 'مش هيتحفظ',
    en: 'Will not be saved',
  },
  'import.savedForReal': {
    ar: 'اتحفظ فعلاً',
    en: 'Actually saved',
  },
  'import.importState': {
    ar: 'حالة الاستيراد',
    en: 'Import state',
  },
  'import.colRow': {
    ar: 'صف',
    en: 'Row',
  },
  'import.colName': {
    ar: 'الاسم',
    en: 'Name',
  },
  'import.colCode': {
    ar: 'الكود',
    en: 'Code',
  },
  'import.colUnitPrice': {
    ar: 'سعر الوحدة',
    en: 'Unit price',
  },
  'import.colCartonPrice': {
    ar: 'سعر الكرتونة',
    en: 'Carton price',
  },
  'import.colUnit': {
    ar: 'الوحدة',
    en: 'Unit',
  },
  'import.colProblem': {
    ar: 'مشكلة',
    en: 'Problem',
  },
  'import.rowRefused': {
    ar: 'الصف ده مش هيتحفظ',
    en: 'This row will not be saved',
  },
  'import.productHint': {
    ar: 'الاسم بس هو المطلوب. الباقي لو عندك، ولو مفيش صورة ممكن تسيبه.',
    en: 'The name is all that is required. The rest only if you have it, and with no picture you can leave that out.',
  },
  'import.name': {
    ar: 'الاسم',
    en: 'Name',
  },
  'import.namePlaceholder': {
    ar: 'شامبو جوز الهند ٤٠٠ مل',
    en: 'Coconut shampoo 400 ml',
  },
  'import.category': {
    ar: 'التصنيف',
    en: 'Category',
  },
  'import.unitsPerCarton': {
    ar: 'الكرتونة كام',
    en: 'Units per carton',
  },
  'import.minimumOrder': {
    ar: 'أقل طلب',
    en: 'Minimum order',
  },
  'import.unitPlaceholder': {
    ar: 'كرتونة',
    en: 'carton',
  },
  'import.pictureOptional': {
    ar: 'صورة (اختياري)',
    en: 'Picture (optional)',
  },
  'import.choosePicture': {
    ar: 'اختار صورة',
    en: 'Choose a picture',
  },
  'import.noPictureChosen': {
    ar: 'مافيش صورة مختارة',
    en: 'No picture chosen',
  },
  'import.savingProduct': {
    ar: 'بنسجل…',
    en: 'Saving…',
  },
  'import.saveProduct': {
    ar: 'سجّل المنتج',
    en: 'Save the product',
  },
  'import.picturesHint': {
    ar: 'كل صورة بتتحول لمنتج، واسمه بيتاخد من اسم الملف وميتعلم عليه إنه مستنتج. الصورة اللي مش مقبولة بتتسمى ومعاها السبب، والباقي بيدخل.',
    en: 'Each picture becomes a product, its name taken from the file name and marked as inferred. A picture that is not accepted is named with its reason, and the rest go in.',
  },
  'import.pictures': {
    ar: 'الصور',
    en: 'Pictures',
  },
  'import.choosePictures': {
    ar: 'اختار صور',
    en: 'Choose pictures',
  },
  'import.uploading': {
    ar: 'بنرفع…',
    en: 'Uploading…',
  },
  'import.uploadPictures': {
    ar: 'ارفع الصور',
    en: 'Upload the pictures',
  },
  'import.historyClose': {
    ar: 'اقفل الاستيرادات اللي فاتت',
    en: 'Close past imports',
  },
  'import.historyShow': {
    ar: 'الاستيرادات اللي فاتت',
    en: 'Past imports',
  },
  'import.noRuns': {
    ar: 'مفيش استيراد اتسجل لسه.',
    en: 'No import has been recorded yet.',
  },
  'import.colFile': {
    ar: 'الملف',
    en: 'File',
  },
  'import.colSource': {
    ar: 'المصدر',
    en: 'Source',
  },
  'import.colState': {
    ar: 'الحالة',
    en: 'State',
  },
  'import.colRows': {
    ar: 'صفوف',
    en: 'Rows',
  },
  'import.colProblems': {
    ar: 'مشاكل',
    en: 'Problems',
  },
  'import.problemsTitle': {
    ar: 'كل مشكلة في الملف: مشاكل الصفوف ومشاكل الملف نفسه',
    en: 'Every problem in the file: row problems and problems with the file itself',
  },
  'import.colSaved': {
    ar: 'اتحفظ',
    en: 'Saved',
  },
  'import.colWhen': {
    ar: 'امتى',
    en: 'When',
  },
  'import.suppliersUnreadable': {
    ar: 'مقدرتش أقرأ الموردين.',
    en: 'I could not read the suppliers.',
  },
  'import.pickSupplierAndFile': {
    ar: 'اختار المورد والملف الأول.',
    en: 'Choose the supplier and the file first.',
  },
  'import.fileUnreadable': {
    ar: 'مقدرتش أقرا الملف.',
    en: 'I could not read the file.',
  },
  'import.savedRows': {
    ar: 'اتحفظ {count} صف.',
    en: 'Saved {count} rows.',
  },
  'import.saveFailed': {
    ar: 'مقدرتش أحفظ الاستيراد.',
    en: 'I could not save the import.',
  },
  'import.productRecorded': {
    ar: 'اتسجل المنتج، والصف اللي بيحمل سعره اتعمل معاه.',
    en: 'The product was recorded, and the row carrying its price was made with it.',
  },
  'import.productFailed': {
    ar: 'المنتج مش اتسجل.',
    en: 'The product was not recorded.',
  },
  'import.noPicturesChosen': {
    ar: 'مافيش صور مختارة',
    en: 'No pictures chosen',
  },
  'import.picturesChosen': {
    ar: '{count} صورة مختارة',
    en: '{count} pictures chosen',
  },
  'import.pickSupplierAndPictures': {
    ar: 'اختار المورد والصور الأول.',
    en: 'Choose the supplier and the pictures first.',
  },
  'import.batchMade': {
    ar: 'منتجات اتعملت من الصور: {saved} من {rows}.',
    en: 'Products made from pictures: {saved} of {rows}.',
  },
  'import.picturesFailed': {
    ar: 'الصور مش اترفعت.',
    en: 'The pictures were not uploaded.',
  },
  'import.commitWithRefused': {
    ar: 'هيتحفظ {saved}، و{refused} مش هيتحفظ لأن فيه مشكلة.',
    en: '{saved} will be saved, and {refused} will not, because of a problem.',
  },
  'import.commitOnly': {
    ar: 'هيتحفظ {saved}.',
    en: '{saved} will be saved.',
  },
  'import.statePreviewed': {
    ar: 'اتقرا ولسه متحفظش',
    en: 'Read, not yet saved',
  },
  'import.stateCommitted': {
    ar: 'اتحفظ',
    en: 'Saved',
  },
  'package.title': {
    ar: 'الباقة قبل البناء',
    en: 'The package before the build',
  },
  'package.intro': {
    ar: 'دي الصفوف اللي هتدخل الباقة بالظبط، من نفس الاستعلام اللي شاشة النتائج بتقرا بيه - عشان المعاينة متختلفش عن اللي البناء هيكتبه. الباقة نفسها لسه بتتبني من شاشة الاستخراج.',
    en: 'These are exactly the rows the package will carry, read through the same query the results screen uses, so the preview cannot disagree with what a build writes. The package itself is still built from the extract screen.',
  },
  'package.supplier': {
    ar: 'المورد',
    en: 'Supplier',
  },
  'package.allSuppliers': {
    ar: 'كل الموردين',
    en: 'All suppliers',
  },
  'package.loading': {
    ar: 'بنجهز المعاينة…',
    en: 'Preparing the preview…',
  },
  'package.rowsInPreview': {
    ar: 'الصفوف في المعاينة',
    en: 'Rows in the preview',
  },
  'package.more': {
    ar: 'فيه أكتر؟',
    en: 'Anything more?',
  },
  'package.yes': {
    ar: 'أيوه',
    en: 'Yes',
  },
  'package.no': {
    ar: 'لأ',
    en: 'No',
  },
  'package.unlinked': {
    ar: 'صفوف مش مربوطة بمنتج',
    en: 'Rows not linked to a product',
  },
  'package.empty': {
    ar: 'مفيش صفوف لسه. الباقة بتتملى من قراءة مورد أو استيراد ملف.',
    en: 'No rows yet. The package fills up from reading a supplier or importing a file.',
  },
  'package.colProduct': {
    ar: 'المنتج',
    en: 'Product',
  },
  'package.colCode': {
    ar: 'الكود',
    en: 'Code',
  },
  'package.colUnit': {
    ar: 'الوحدة',
    en: 'Unit',
  },
  'package.colPrice': {
    ar: 'السعر',
    en: 'Price',
  },
  'package.colSource': {
    ar: 'المصدر',
    en: 'Source',
  },
  'package.colRead': {
    ar: 'اتقرا',
    en: 'Read',
  },
  'package.colProblem': {
    ar: 'مشكلة',
    en: 'Problem',
  },
  'package.problemPrice': {
    ar: 'السعر ناقص',
    en: 'Price missing',
  },
  'package.problemUnit': {
    ar: 'الوحدة ناقصة',
    en: 'Unit missing',
  },
  'package.problemSource': {
    ar: 'المصدر مش مسجل',
    en: 'Source not recorded',
  },
  'package.problemReadAt': {
    ar: 'مفيش تاريخ قراءة',
    en: 'No reading date',
  },
  'package.suppliersUnreadable': {
    ar: 'مقدرتش أقرا الموردين.',
    en: 'I could not read the suppliers.',
  },
  'package.previewFailed': {
    ar: 'مقدرتش أجهز المعاينة.',
    en: 'I could not prepare the preview.',
  },
  'orders.title': {
    ar: 'طلبات البايلوت',
    en: 'Pilot orders',
  },
  'orders.intro': {
    ar: 'الطلب بيتبني على نسخة باقة، وبينزل عليه الباك اللي اخترته، وبالسعر اللي كتبته. تسجيل الطلب مش بيبعت حاجة للمشتري: اللينك بيتفتح لما تأكد الدفع بنفسك. المنتج ده مش بياخد فلوس: مفيش بوابة دفع ولا كارت ولا تحصيل تلقائي.',
    en: 'An order is built on a package version, carries the pack you choose, at the price you type. Recording an order sends the buyer nothing: the link opens when you confirm the payment yourself. This product takes no money: no payment gateway, no card, no automatic collection.',
  },
  'orders.refresh': {
    ar: 'حدّث',
    en: 'Refresh',
  },
  'orders.tryAgain': {
    ar: 'حاول تاني',
    en: 'Try again',
  },
  'orders.newOrder': {
    ar: 'طلب جديد',
    en: 'A new order',
  },
  'orders.noDrafts': {
    ar: 'مفيش نسخ باقة لسه. اعمل باقة من صفحة الباقة الأول، وبعدها الطلب هيلاقيها هنا.',
    en: 'No package versions yet. Make a package from the package screen first, and the order will find it here.',
  },
  'orders.draft': {
    ar: 'نسخة الباقة',
    en: 'Package version',
  },
  'orders.chooseDraft': {
    ar: 'اختار نسخة',
    en: 'Choose a version',
  },
  'orders.versionOption': {
    ar: 'نسخة {version} — {id}',
    en: 'Version {version} — {id}',
  },
  'orders.versionApproved': {
    ar: 'نسخة {version} — {id} — سعر معتمد: {price}',
    en: 'Version {version} — {id} — approved price: {price}',
  },
  'orders.pack': {
    ar: 'الباك اللي بيتسلّم',
    en: 'The pack that is delivered',
  },
  'orders.noPack': {
    ar: 'من غير باك (يتحدد بعدين)',
    en: 'No pack (decided later)',
  },
  'orders.packOption': {
    ar: '{name} — {when} — {rows}',
    en: '{name} — {when} — {rows}',
  },
  'orders.rows': {
    ar: '{count} صف',
    en: '{count} rows',
  },
  'orders.rowOne': {
    ar: 'صف واحد',
    en: '1 row',
  },
  'orders.amount': {
    ar: 'المبلغ',
    en: 'Amount',
  },
  'orders.currency': {
    ar: 'العملة',
    en: 'Currency',
  },
  'orders.place': {
    ar: 'سجّل الطلب',
    en: 'Record the order',
  },
  'orders.totals': {
    ar: 'الإجماليات',
    en: 'Totals',
  },
  'orders.totalsHint': {
    ar: 'المحصّل هو اللي اتأكد استلامه، والمردود اللي رجع، والصافي الفرق بينهم. اللي لسه ما اتدفعش مش داخل في المحصّل.',
    en: 'Collected is what was confirmed received, refunded is what went back, and net is the difference. Anything not yet paid is not in collected.',
  },
  'orders.noTotals': {
    ar: 'مفيش إجماليات لسه. بتبان أول ما أول طلب يتأكد.',
    en: 'No totals yet. They appear as soon as the first order is confirmed.',
  },
  'orders.colCurrency': {
    ar: 'العملة',
    en: 'Currency',
  },
  'orders.colOrders': {
    ar: 'طلبات',
    en: 'Orders',
  },
  'orders.colConfirmed': {
    ar: 'مؤكد',
    en: 'Confirmed',
  },
  'orders.colCollected': {
    ar: 'المحصّل',
    en: 'Collected',
  },
  'orders.colRefunded': {
    ar: 'المردود',
    en: 'Refunded',
  },
  'orders.colNet': {
    ar: 'الصافي',
    en: 'Net',
  },
  'orders.list': {
    ar: 'الطلبات',
    en: 'Orders',
  },
  'orders.reading': {
    ar: 'بنقرا الطلبات…',
    en: 'Reading the orders…',
  },
  'orders.noOrders': {
    ar: 'مفيش طلبات متسجلة لسه.',
    en: 'No orders recorded yet.',
  },
  'orders.colReference': {
    ar: 'المرجع',
    en: 'Reference',
  },
  'orders.colState': {
    ar: 'الحالة',
    en: 'State',
  },
  'orders.colVersion': {
    ar: 'النسخة',
    en: 'Version',
  },
  'orders.colDownload': {
    ar: 'التحميل',
    en: 'Download',
  },
  'orders.colAction': {
    ar: 'الإجراء',
    en: 'Action',
  },
  'orders.open': {
    ar: 'مفتوح',
    en: 'Open',
  },
  'orders.locked': {
    ar: 'مقفول',
    en: 'Locked',
  },
  'orders.confirmPayment': {
    ar: 'أكّد الدفع',
    en: 'Confirm the payment',
  },
  'orders.reject': {
    ar: 'ارفض',
    en: 'Reject',
  },
  'orders.refund': {
    ar: 'رد المبلغ',
    en: 'Refund',
  },
  'orders.confirmTitle': {
    ar: 'تأكيد دفع {reference}؟',
    en: 'Confirm the payment for {reference}?',
  },
  'orders.rejectTitle': {
    ar: 'رفض {reference}؟',
    en: 'Reject {reference}?',
  },
  'orders.refundTitle': {
    ar: 'رد مبلغ {reference}؟',
    en: 'Refund {reference}?',
  },
  'orders.confirmHint': {
    ar: 'التأكيد بيفتح التنزيل للمشتري وبيبدأ نافذة التلاتين يوم. مش هينفع ترجّع الطلب لـ«مستني التأكيد» بعد كده، والحاجة الوحيدة اللي تفضل قدامك هي رد المبلغ.',
    en: 'Confirming opens the download for the buyer and starts the thirty-day window. The order cannot go back to waiting for confirmation after this, and the only thing left in front of you is a refund.',
  },
  'orders.rejectHint': {
    ar: 'الرفض نهائي: الطلب المرفوض مش هينفع يتأكد بعد كده. اكتب السبب، لأنه بيفضل على الطلب.',
    en: 'A rejection is final: a rejected order cannot be confirmed afterwards. Write the reason, because it stays on the order.',
  },
  'orders.refundHint': {
    ar: 'الرد نهائي ومش هينفع يترجع، وبيقفل تنزيل المشتري على طول - حتى لو لسه فيه وقت باقي في النافذة.',
    en: 'A refund is final and cannot be undone, and it closes the buyer\'s download straight away, even if there is time left in the window.',
  },
  'orders.transferReference': {
    ar: 'مرجع التحويل',
    en: 'Transfer reference',
  },
  'orders.reason': {
    ar: 'السبب',
    en: 'Reason',
  },
  'orders.confirmedBy': {
    ar: 'اللي أكّد',
    en: 'Confirmed by',
  },
  'orders.refundedBy': {
    ar: 'اللي رد',
    en: 'Refunded by',
  },
  'orders.rejectOrder': {
    ar: 'ارفض الطلب',
    en: 'Reject the order',
  },
  'orders.refundAmount': {
    ar: 'رد المبلغ',
    en: 'Refund the amount',
  },
  'orders.leave': {
    ar: 'سيبها',
    en: 'Leave it',
  },
  'orders.readFailed': {
    ar: 'مش قادرين نجيب الطلبات دلوقتي.',
    en: 'We cannot read the orders right now.',
  },
  'orders.needsThree': {
    ar: 'الطلب محتاج باقة وسعر وعملة.',
    en: 'An order needs a package, a price and a currency.',
  },
  'orders.placed': {
    ar: 'الطلب {reference} اتسجل. مش هيتبعت للمشتري قبل ما تأكد الدفع.',
    en: 'Order {reference} was recorded. Nothing is sent to the buyer until you confirm the payment.',
  },
  'orders.placeFailed': {
    ar: 'الطلب مأسجلش. جرّب تاني.',
    en: 'The order was not recorded. Try again.',
  },
  'orders.stateConfirmed': {
    ar: 'مدفوع ومتأكد',
    en: 'Paid and confirmed',
  },
  'orders.stateRefunded': {
    ar: 'اترد',
    en: 'Refunded',
  },
  'orders.stateRejected': {
    ar: 'مرفوض',
    en: 'Rejected',
  },
  'orders.stateDelivered': {
    ar: 'اتسلّم',
    en: 'Delivered',
  },
  'orders.statePending': {
    ar: 'مستني التأكيد',
    en: 'Waiting for confirmation',
  },
  'orders.actionFailed': {
    ar: 'الحاجة دي مأسجلتش. جرّب تاني.',
    en: 'That was not recorded. Try again.',
  },
  'orders.doneConfirmed': {
    ar: 'الطلب {reference} اتأكد، والتنزيل اتفتح للمشتري.',
    en: 'Order {reference} was confirmed and the download opened for the buyer.',
  },
  'orders.doneRejected': {
    ar: 'الطلب {reference} اترفض، ومش هيتأكد تاني.',
    en: 'Order {reference} was rejected and will not be confirmed.',
  },
  'orders.doneRefunded': {
    ar: 'الطلب {reference} اترد، والتنزيل اتقفل.',
    en: 'Order {reference} was refunded and the download closed.',
  },
  'jobs.title': {
    ar: 'المهام',
    en: 'Jobs',
  },
  'jobs.intro': {
    ar: 'كل شغلانة اشتغلت أو لسه بتشتغل، حالتها، وسبب وقوفها لو وقفت. الصفحة دي للمشرفين بس، وأي حد تاني مش هيشوفها.',
    en: 'Every job that ran or is still running, its state, and why it stopped if it did. This screen is for supervisors only, and nobody else sees it.',
  },
  'jobs.refresh': {
    ar: 'حدّث',
    en: 'Refresh',
  },
  'jobs.tryAgain': {
    ar: 'حاول تاني',
    en: 'Try again',
  },
  'jobs.reading': {
    ar: 'بنقرا الطابور…',
    en: 'Reading the queue…',
  },
  'jobs.empty': {
    ar: 'الطابور فاضي دلوقتي: مفيش مهام متسجلة.',
    en: 'The queue is empty right now: no jobs recorded.',
  },
  'jobs.colKind': {
    ar: 'النوع',
    en: 'Kind',
  },
  'jobs.colSource': {
    ar: 'المصدر',
    en: 'Source',
  },
  'jobs.colState': {
    ar: 'الحالة',
    en: 'State',
  },
  'jobs.colAttempts': {
    ar: 'المحاولات',
    en: 'Attempts',
  },
  'jobs.colProgress': {
    ar: 'التقدم',
    en: 'Progress',
  },
  'jobs.colLastError': {
    ar: 'آخر خطأ',
    en: 'Last error',
  },
  'jobs.detailAria': {
    ar: 'تفاصيل المهمة',
    en: 'Job details',
  },
  'jobs.close': {
    ar: 'اقفل',
    en: 'Close',
  },
  'jobs.fieldJob': {
    ar: 'المهمة',
    en: 'Job',
  },
  'jobs.fieldSource': {
    ar: 'المصدر',
    en: 'Source',
  },
  'jobs.fieldState': {
    ar: 'الحالة',
    en: 'State',
  },
  'jobs.fieldAttempts': {
    ar: 'المحاولات',
    en: 'Attempts',
  },
  'jobs.fieldProgress': {
    ar: 'التقدم',
    en: 'Progress',
  },
  'jobs.fieldLeaseOwner': {
    ar: 'مين شغال عليها',
    en: 'Being worked on by',
  },
  'jobs.fieldLeaseExpires': {
    ar: 'الحيازة بتنتهي',
    en: 'Lease ends',
  },
  'jobs.whyStopped': {
    ar: 'ليه وقفت',
    en: 'Why it stopped',
  },
  'jobs.noError': {
    ar: 'مفيش خطأ مسجل على المهمة دي.',
    en: 'No error is recorded on this job.',
  },
  'jobs.readFailed': {
    ar: 'مش قادرين نجيب المهام دلوقتي.',
    en: 'We cannot read the jobs right now.',
  },
  'quality.title': {
    ar: 'طابور المراجعة',
    en: 'Review queue',
  },
  'quality.intro': {
    ar: 'الصفوف اللي الباقات المبنية علّمت عليها، من كل الباقات في مكان واحد، وكل صف جنبه اللي ناقصه في كلام المنتج نفسه. القرار اللي بيتسجل هنا بيمشي على الباقة الجاية، ومحدش بيقدر يغيّر صف من غير سبب مكتوب.',
    en: 'The rows the built packs flagged, from every pack in one place, each with what is missing from it in the product\'s own words. A decision recorded here carries to the next pack, and nobody changes a row without a written reason.',
  },
  'quality.refresh': {
    ar: 'حدّث',
    en: 'Refresh',
  },
  'quality.tryAgain': {
    ar: 'حاول تاني',
    en: 'Try again',
  },
  'quality.reading': {
    ar: 'بنقرا الطابور…',
    en: 'Reading the queue…',
  },
  'quality.historyUnknown': {
    ar: 'مقدرناش نقرا سجل القرارات، فحالة كل صف مش معروفة. الصفوف كلها معروضة بدل ما نخبي منها حاجة.',
    en: 'We could not read the decisions record, so each row\'s state is unknown. Every row is shown rather than hiding some of them.',
  },
  'quality.unreadablePacksOne': {
    ar: 'باقة محفوظة واحدة مقدرناش نقرا صفوفها، فهي مش في الطابور ده.',
    en: '{count} saved pack could not be read, so it is not in this queue.',
  },
  'quality.unreadablePacks': {
    ar: '{count} باقة محفوظة مقدرناش نقرا صفوفها، فهي مش في الطابور ده.',
    en: '{count} saved packs could not be read, so they are not in this queue.',
  },
  'quality.truncated': {
    ar: 'الطابور أطول من اللي الصفحة بتعرضه، فده أول {count} صف بس.',
    en: 'The queue is longer than this page shows, so this is only the first {count} rows.',
  },
  'quality.dialogAria': {
    ar: 'تسجيل قرار',
    en: 'Record a decision',
  },
  'quality.decisionOn': {
    ar: 'قرار على «{name}»:',
    en: 'A decision on «{name}»:',
  },
  'quality.rowNoName': {
    ar: 'صف من غير اسم',
    en: 'a row with no name',
  },
  'quality.approve': {
    ar: 'اعتماد زي ما هو',
    en: 'Approve as it is',
  },
  'quality.suppress': {
    ar: 'استبعاد من الباقات',
    en: 'Take out of the packs',
  },
  'quality.restore': {
    ar: 'رجوع للباقات',
    en: 'Back into the packs',
  },
  'quality.correct': {
    ar: 'تصحيح قيمة',
    en: 'Correct a value',
  },
  'quality.field': {
    ar: 'الحقل',
    en: 'Field',
  },
  'quality.fieldPlaceholder': {
    ar: 'name أو price',
    en: 'name or price',
  },
  'quality.newValue': {
    ar: 'القيمة الجديدة',
    en: 'New value',
  },
  'quality.reason': {
    ar: 'السبب (مطلوب)',
    en: 'Reason (required)',
  },
  'quality.reasonHint': {
    ar: 'السبب هو اللي بيخلي القرار قابل للمراجعة بعدين، فمن غيره القرار مش هيتسجل - والزرار مش هيتفتح غير لما تكتبه.',
    en: 'The reason is what makes the decision reviewable later, so without it the decision is not recorded - and the button does not open until you write it.',
  },
  'quality.saving': {
    ar: 'بنسجل…',
    en: 'Saving…',
  },
  'quality.record': {
    ar: 'سجّل القرار',
    en: 'Record the decision',
  },
  'quality.leave': {
    ar: 'لأ، سيبه',
    en: 'No, leave it',
  },
  'quality.empty': {
    ar: 'مفيش صفوف محتاجة قرار دلوقتي.',
    en: 'No rows need a decision right now.',
  },
  'quality.inQueue': {
    ar: '{count} صف في الطابور.',
    en: '{count} rows in the queue.',
  },
  'quality.rowOne': {
    ar: 'صف واحد في الطابور.',
    en: '1 row in the queue.',
  },
  'quality.colRow': {
    ar: 'الصف',
    en: 'Row',
  },
  'quality.colPack': {
    ar: 'الباقة',
    en: 'Pack',
  },
  'quality.colState': {
    ar: 'الحالة',
    en: 'State',
  },
  'quality.colMissing': {
    ar: 'اللي ناقصه',
    en: 'What is missing',
  },
  'quality.colActions': {
    ar: 'إجراءات',
    en: 'Actions',
  },
  'quality.noName': {
    ar: 'من غير اسم',
    en: 'No name',
  },
  'quality.actApprove': {
    ar: 'اعتمده',
    en: 'Approve',
  },
  'quality.actCorrect': {
    ar: 'صحّح',
    en: 'Correct',
  },
  'quality.actRestore': {
    ar: 'رجّعه',
    en: 'Put it back',
  },
  'quality.actSuppress': {
    ar: 'استبعده',
    en: 'Take it out',
  },
  'quality.readFailed': {
    ar: 'مقدرتش أقرأ الطابور.',
    en: 'I could not read the queue.',
  },
  'quality.saved': {
    ar: 'اتسجل القرار. الباقة الجاية هتمشي عليه.',
    en: 'The decision was recorded. The next pack will follow it.',
  },
  'quality.saveFailed': {
    ar: 'القرار ميتسجلش.',
    en: 'The decision was not recorded.',
  },
  'quality.decisionNotShown': {
    ar: 'مش معروض',
    en: 'Not shown',
  },
  'quality.decisionAccepted': {
    ar: 'مقبول زي ما هو',
    en: 'Accepted as it is',
  },
  'quality.decisionUnknown': {
    ar: 'مش عارفين',
    en: 'Unknown',
  },
  'quality.decisionNone': {
    ar: 'لسه من غير قرار',
    en: 'No decision yet',
  },
  'quality.statusValid': {
    ar: 'سليم',
    en: 'Valid',
  },
  'quality.statusNeedsReview': {
    ar: 'محتاج مراجعة',
    en: 'Needs review',
  },
  'quality.statusRejected': {
    ar: 'مرفوض',
    en: 'Rejected',
  },
  'quality.problemNoName': {
    ar: 'من غير اسم',
    en: 'No name',
  },
  'quality.problemNoPrice': {
    ar: 'من غير سعر',
    en: 'No price',
  },
  'quality.problemNoSku': {
    ar: 'من غير كود',
    en: 'No SKU',
  },
  'quality.problemNoUnits': {
    ar: 'من غير عدد في الكرتونة',
    en: 'No units per carton',
  },
  'quality.problemTextOnly': {
    ar: 'من النص بس، الصورة متقرتش',
    en: 'Text only, the picture was not read',
  },
  'quality.problemNeedsReview': {
    ar: 'محتاج مراجعة',
    en: 'Needs review',
  },
  'quality.fieldName': {
    ar: 'الاسم',
    en: 'Name',
  },
  'quality.fieldPrice': {
    ar: 'السعر',
    en: 'Price',
  },
  'quality.fieldSku': {
    ar: 'الكود',
    en: 'SKU',
  },
  'quality.fieldUnits': {
    ar: 'عدد الكرتونة',
    en: 'Units per carton',
  },
  'quality.fieldUnit': {
    ar: 'الوحدة',
    en: 'Unit',
  },
  'quality.fieldMinimum': {
    ar: 'أقل كمية',
    en: 'Minimum order',
  },
  'cache.title': {
    ar: 'الكاش',
    en: 'Cache',
  },
  'cache.intro': {
    ar: 'الملفات اللي اتبنت قبل كده ومحفوظة عندنا، عشان البناء الجاي لنفس المصدر ميقريش المصدر تاني. الصفحة دي للمشرفين بس.',
    en: 'The files built before and kept here, so the next build of the same source does not read the source again. This screen is for supervisors only.',
  },
  'cache.refresh': {
    ar: 'حدّث',
    en: 'Refresh',
  },
  'cache.tryAgain': {
    ar: 'حاول تاني',
    en: 'Try again',
  },
  'cache.hoursTitle': {
    ar: 'مدة استخدام الملفات المحفوظة',
    en: 'How long a stored file is used',
  },
  'cache.hoursIntro': {
    ar: 'البناء بيستخدم الملف المحفوظ طول المدة دي، وبعدها بيقرا المصدر من الأول.',
    en: 'A build uses the stored file for this long, then reads the source from the start.',
  },
  'cache.inForceNow': {
    ar: 'المحفوظ دلوقتي: {value}',
    en: 'In force now: {value}',
  },
  'cache.newHours': {
    ar: 'مدة جديدة بالساعات',
    en: 'A new duration in hours',
  },
  'cache.saving': {
    ar: 'بنحفظ…',
    en: 'Saving…',
  },
  'cache.save': {
    ar: 'احفظ المدة',
    en: 'Save the duration',
  },
  'cache.rangeHint': {
    ar: 'الافتراضي لو مفيش حاجة محفوظة: {default}. المدى المسموح: من {min} إلى {max} ساعة. سيب الخانة فاضية ترجع للافتراضي.',
    en: 'The default when nothing is saved: {default}. Allowed range: {min} to {max} hours. Leave the box empty to go back to the default.',
  },
  'cache.storedTitle': {
    ar: 'اللي محفوظ دلوقتي',
    en: 'What is stored now',
  },
  'cache.reading': {
    ar: 'بنقرا الكاش…',
    en: 'Reading the cache…',
  },
  'cache.empty': {
    ar: 'كل بناء بيقرا مصدره من الأول.',
    en: 'Every build reads its source from the start.',
  },
  'cache.summary': {
    ar: '{count} ملف محفوظ، إجمالي {total}.',
    en: '{count} stored files, {total} in total.',
  },
  'cache.summaryOne': {
    ar: 'ملف محفوظ واحد، إجمالي {total}.',
    en: '1 stored file, {total} in total.',
  },
  'cache.colSource': {
    ar: 'المصدر',
    en: 'Source',
  },
  'cache.colKind': {
    ar: 'النوع',
    en: 'Kind',
  },
  'cache.colBuilt': {
    ar: 'اتبنى إمتى',
    en: 'Built',
  },
  'cache.colProducts': {
    ar: 'المنتجات',
    en: 'Products',
  },
  'cache.colReader': {
    ar: 'القارئ',
    en: 'Reader',
  },
  'cache.colSize': {
    ar: 'الحجم',
    en: 'Size',
  },
  'cache.clearTitle': {
    ar: 'مسح الكاش',
    en: 'Empty the cache',
  },
  'cache.clearHint': {
    ar: 'المسح بيشيل كل الملفات المحفوظة. أول بناء لكل مصدر بعد كده هيقرا المصدر من الأول تاني.',
    en: 'Emptying removes every stored file. The next build of each source reads the source again from the start.',
  },
  'cache.clearButton': {
    ar: 'امسح الكاش',
    en: 'Empty the cache',
  },
  'cache.clearAsk': {
    ar: 'لو مسحت الكاش، أول بناء للمصادر دي هيرجع يقرا المصدر من الأول ويصرف قراءة حقيقية. تكمل؟',
    en: 'If you empty the cache, the next build of these sources reads the source again and spends a real read. Continue?',
  },
  'cache.clearing': {
    ar: 'بنمسح…',
    en: 'Emptying…',
  },
  'cache.clearYes': {
    ar: 'أيوه، امسح',
    en: 'Yes, empty it',
  },
  'cache.leave': {
    ar: 'لأ، سيبه',
    en: 'No, leave it',
  },
  'cache.settingsUnreadable': {
    ar: 'مش قادرين نقرا الإعدادات دلوقتي.',
    en: 'We cannot read the settings right now.',
  },
  'cache.cacheUnreadable': {
    ar: 'مش قادرين نقرا الكاش دلوقتي.',
    en: 'We cannot read the cache right now.',
  },
  'cache.saved': {
    ar: 'اتحفظ. البناء الجاي هيمشي على الرقم ده.',
    en: 'Saved. The next build will follow this number.',
  },
  'cache.saveFailed': {
    ar: 'مش قادرين نحفظ الرقم ده.',
    en: 'We cannot save this number.',
  },
  'cache.cleared': {
    ar: 'اتمسح {count} ملف محفوظ. البناء الجاي للمصادر دي هيقرا المصدر من الأول.',
    en: '{count} stored files were removed. The next build of these sources reads the source from the start.',
  },
  'cache.clearedOne': {
    ar: 'اتمسح ملف محفوظ واحد. البناء الجاي للمصادر دي هيقرا المصدر من الأول.',
    en: '1 stored file was removed. The next build of these sources reads the source from the start.',
  },
  'cache.clearFailed': {
    ar: 'مش قادرين نمسح الكاش دلوقتي.',
    en: 'We cannot empty the cache right now.',
  },
  'cache.hoursDefault': {
    ar: '{hours} — مفيش حاجة محفوظة، فده الافتراضي',
    en: '{hours} — nothing is saved, so this is the default',
  },
  'cache.hoursMine': {
    ar: '{hours} — انت اللي ظبطتها',
    en: '{hours} — you set this one',
  },
  'cache.hoursMany': {
    ar: '{count} ساعة',
    en: '{count} hours',
  },
  'cache.hoursOne': {
    ar: 'ساعة واحدة',
    en: '1 hour',
  },
  'access.title': {
    ar: 'الصلاحيات',
    en: 'Access',
  },
  'access.intro': {
    ar: 'اللي في القائمة دي بس هو اللي بيدخل. مفيش تسجيل، والأدمن هو اللي بيضيف الإيميل ويشيله، ويحدد لكل واحد كام محاولة بيبي. لو المحاولات خلصت، الاستخراج بيتوقف لحد ما تزوّدها. ولو حد نسي الباسورد، تفضّره من هنا من غير إيميل — وبعدها بيعمل باسورد جديد أول ما يدخل.',
    en: 'Only the people on this list get in. There is no sign-up: an admin adds and removes each email, and sets how many tries each person gets. When the tries run out, extraction stops until you raise them. And if somebody forgets their password, you clear it from here without an email - they set a new one the first time they sign in.',
  },
  'access.sampleLabel': {
    ar: 'عدد المنتجات اللي جدول النتائج بيعرضها (عيّنة — الملف بياخد كل المنتجات)',
    en: 'How many products the results table shows (a sample - the file carries every product)',
  },
  'access.sampleShows': {
    ar: 'الجدول بيعرض {count} منتج، والملف بياخد كل المنتجات.',
    en: 'The table shows {count} products, and the file carries every product.',
  },
  'access.emptySearches': {
    ar: 'البحث اللي مارجعش ولا منتج يتحسب من المحاولات',
    en: 'A search that came back with nothing counts against the tries',
  },
  'access.countingOn': {
    ar: 'بيتحسب دلوقتي',
    en: 'counted now',
  },
  'access.countingOff': {
    ar: 'مش بيتحسب دلوقتي',
    en: 'not counted now',
  },
  'access.localOnly': {
    ar: 'من غير أي مزود — قراءة محلية بس',
    en: 'No provider at all - the local reader only',
  },
  'access.localOnlyOn': {
    ar: 'البناء مش بيستخدم أي API',
    en: 'the build uses no API',
  },
  'access.localOnlyOff': {
    ar: 'البناء ممكن يستخدم مزود',
    en: 'the build may use a provider',
  },
  'access.running': {
    ar: 'شغال',
    en: 'on',
  },
  'access.off': {
    ar: 'مقفول',
    en: 'off',
  },
  'access.cacheTitle': {
    ar: 'الكاش',
    en: 'Cache',
  },
  'access.cacheIntro': {
    ar: 'الباكات المحفوظة من آخر بناء لكل مصدر. لو المصدر مفيش فيه جديد، البناء بيرجّع الملف المحفوظ بدل ما ينزّل تاني. حذف أي صف معناه إن أول بناء للمصدر ده هيبقى بناء حقيقي من الأول.',
    en: 'The packs saved from the last build of each source. If a source has nothing new, a build returns the saved file instead of downloading again. Deleting a row means the next build of that source is a real build from the start.',
  },
  'access.cacheEmpty': {
    ar: 'مفيش حاجة محفوظة في الكاش دلوقتي.',
    en: 'Nothing is stored in the cache right now.',
  },
  'access.colSource': {
    ar: 'المصدر',
    en: 'Source',
  },
  'access.colBuilt': {
    ar: 'اتعمل امتى',
    en: 'Built',
  },
  'access.colReader': {
    ar: 'اللي قراه',
    en: 'Read by',
  },
  'access.colProducts': {
    ar: 'منتجات',
    en: 'Products',
  },
  'access.colSize': {
    ar: 'الحجم',
    en: 'Size',
  },
  'access.colActions': {
    ar: 'إجراءات',
    en: 'Actions',
  },
  'access.colSelect': {
    ar: 'اختيار',
    en: 'Select',
  },
  'access.colEmail': {
    ar: 'البريد',
    en: 'Email',
  },
  'access.colState': {
    ar: 'الحالة',
    en: 'State',
  },
  'access.colAttempts': {
    ar: 'المحاولات',
    en: 'Tries',
  },
  'access.colAdded': {
    ar: 'اتضاف',
    en: 'Added',
  },
  'access.delete': {
    ar: 'احذف',
    en: 'Delete',
  },
  'access.clearConfirm': {
    ar: 'متأكد؟ اضغط تاني وده هيفضي الكاش كله',
    en: 'Sure? Press again and this empties the whole cache',
  },
  'access.clearAll': {
    ar: 'امسح الكاش كله',
    en: 'Empty the whole cache',
  },
  'access.selected': {
    ar: '{count} مختارين',
    en: '{count} selected',
  },
  'access.selectedOne': {
    ar: 'واحد مختار',
    en: '1 selected',
  },
  'access.revoke': {
    ar: 'الغي الصلاحية',
    en: 'Revoke access',
  },
  'access.counterLabel': {
    ar: 'كاونتر موحد',
    en: 'One counter for all',
  },
  'access.apply': {
    ar: 'طبّق',
    en: 'Apply',
  },
  'access.emailsTitle': {
    ar: 'الإيميلات المسموحة',
    en: 'Allowed emails',
  },
  'access.addEmail': {
    ar: 'ضيف إيميل',
    en: 'Add an email',
  },
  'access.noEmails': {
    ar: 'مفيش إيميلات مسموحة لسه. أول إيميل تضيفه هو اللي هيدخل.',
    en: 'No allowed emails yet. The first email you add is the one that gets in.',
  },
  'access.selectAll': {
    ar: 'اختار الكل',
    en: 'Select all',
  },
  'access.selectRow': {
    ar: 'اختار {email}',
    en: 'Select {email}',
  },
  'access.allowanceAria': {
    ar: 'محاولات {email}',
    en: 'Tries for {email}',
  },
  'access.noPassword': {
    ar: 'لسه ماعملش باسورد',
    en: 'No password yet',
  },
  'access.lastSignIn': {
    ar: 'آخر دخول {date}',
    en: 'Last sign-in {date}',
  },
  'access.allowed': {
    ar: 'مسموح',
    en: 'Allowed',
  },
  'access.revoked': {
    ar: 'ملغي',
    en: 'Revoked',
  },
  'access.of': {
    ar: 'من',
    en: 'of',
  },
  'access.usedOf': {
    ar: '{used} من',
    en: '{used} of',
  },
  'access.unlimited': {
    ar: 'غير حد',
    en: 'no limit',
  },
  'access.addedOn': {
    ar: 'اتضاف {date}',
    en: 'Added {date}',
  },
  'access.ownerRow': {
    ar: 'مالك الحساب',
    en: 'Account owner',
  },
  'access.newPassword': {
    ar: 'باسورد جديد',
    en: 'New password',
  },
  'access.reallow': {
    ar: 'ارجع الصلاحية',
    en: 'Restore access',
  },
  'access.bulkRevokeTitle': {
    ar: 'توقف {count} حسابات؟',
    en: 'Stop {count} accounts?',
  },
  'access.bulkDeleteTitle': {
    ar: 'تحذف {count} حسابات؟',
    en: 'Delete {count} accounts?',
  },
  'access.bulkAllowanceTitle': {
    ar: 'تحدد كاونتر {count} حسابات؟',
    en: 'Set the counter for {count} accounts?',
  },
  'access.allowanceCount': {
    ar: 'عدد المحاولات',
    en: 'Number of tries',
  },
  'access.bulkRevokeBody': {
    ar: 'الحسابات دي مش هتقدر تدخل، بس بتفضل في القائمة بكاونترها وسجلها، وتقدر ترجعها في أي وقت.',
    en: 'These accounts cannot sign in, but they stay in the list with their counter and history, and you can bring them back at any time.',
  },
  'access.bulkDeleteBody': {
    ar: 'الحذف مش زي إلغاء الصلاحية: الحساب بيتشال خالص هو وعدّاده ومش بيرجع تاني. اللي محتاج توقفه بس، الغي صلاحيته.',
    en: 'Deleting is not the same as revoking: the account goes with its counter and does not come back. If you only need it stopped, revoke it.',
  },
  'access.bulkAllowanceBody': {
    ar: 'الرقم ده هو اللي كل حساب مختار هياخده. اللي استخدموه خلاص بيتحسب، والباقي بيتحسب من الرقم الجديد.',
    en: 'This number is what every selected account gets. What they already used still counts, and the rest counts from the new number.',
  },
  'access.deleteFinal': {
    ar: 'احذف نهائي',
    en: 'Delete for good',
  },
  'access.leave': {
    ar: 'سيبها',
    en: 'Leave it',
  },
  'access.resetTitle': {
    ar: 'تصفّر باسورد {email}؟',
    en: 'Reset the password for {email}?',
  },
  'access.rowDeleteTitle': {
    ar: 'تحذف {email} خالص؟',
    en: 'Delete {email} for good?',
  },
  'access.rowRevokeTitle': {
    ar: 'تلغي صلاحية {email}؟',
    en: 'Revoke access for {email}?',
  },
  'access.resetBody': {
    ar: 'كلمة المرور الحالية هتتشال، وأول ما يدخل بالإيميل ده هيتطلب منه يحدد كلمة مرور جديدة. المحاولات والصلاحية زي ما هما.',
    en: 'The current password is removed, and the first sign-in with this email asks for a new one. The tries and the access stay as they are.',
  },
  'access.rowDeleteBody': {
    ar: 'الحذف مش زي إلغاء الصلاحية: الحساب بيتشال هو وعدّاده ولينكات الباسورد بتاعته، ومش بيرجع تاني. لو محتاج توقفه بس، الغي صلاحيته.',
    en: 'Deleting is not the same as revoking: the account goes with its counter and its password links, and does not come back. If you only need it stopped, revoke it.',
  },
  'access.rowRevokeBody': {
    ar: 'الحساب مش هيقدر يدخل، بس بيفضل في القائمة بكاونتره وسجله، وتقدر ترجعه في أي وقت.',
    en: 'The account cannot sign in, but it stays in the list with its counter and history, and you can bring it back at any time.',
  },
  'access.resetButton': {
    ar: 'صفّر الباسورد',
    en: 'Reset the password',
  },
  'access.newEmailTitle': {
    ar: 'ضيف إيميل جديد',
    en: 'Add a new email',
  },
  'access.addButton': {
    ar: 'ضيف الإيميل',
    en: 'Add the email',
  },
  'access.addHint': {
    ar: 'عدد المحاولات اللي هيتدخل بيها الاستخراج، تقدر تزوّدها أو تقللها بعدين من القائمة.',
    en: 'How many tries they get for extraction; you can raise or lower it later from the list.',
  },
  'access.cacheDeleted': {
    ar: 'اتمسح. أول بناء للمصدر ده هيبقى بناء حقيقي.',
    en: 'Removed. The next build of this source is a real build.',
  },
  'access.deleteFailed': {
    ar: 'الحذف ماتمش.',
    en: 'The delete did not go through.',
  },
  'access.cacheCleared': {
    ar: 'الكاش اتفضى: {count} ملف. أول بناء لأي مصدر هيبقى بناء حقيقي.',
    en: 'The cache was emptied: {count} files. The next build of any source is a real build.',
  },
  'access.clearFailed': {
    ar: 'مسح الكاش مامشيش.',
    en: 'Emptying the cache did not go through.',
  },
  'access.sampleRange': {
    ar: 'عدد المنتجات في الجدول لازم يكون من {min} لـ {max}.',
    en: 'The products in the table have to be between {min} and {max}.',
  },
  'access.settingsSaved': {
    ar: 'اتحفظ.',
    en: 'Saved.',
  },
  'access.settingsFailed': {
    ar: 'الإعداد ماتحفظش.',
    en: 'The setting was not saved.',
  },
  'access.bulkDeleted': {
    ar: 'اتشال {count} حساب.',
    en: '{count} accounts were removed.',
  },
  'access.bulkRevoked': {
    ar: 'اتوقف {count} حساب. الحسابات لسه في القائمة.',
    en: '{count} accounts were stopped. They stay in the list.',
  },
  'access.bulkAllowance': {
    ar: 'الكاونتر اتحدد لـ {count} حساب.',
    en: 'The counter was set for {count} accounts.',
  },
  'access.bulkFailed': {
    ar: 'الإجراء ماتنفذش.',
    en: 'The action did not go through.',
  },
  'access.accountsUnreadable': {
    ar: 'مقدرتش أقرأ الحسابات.',
    en: 'I could not read the accounts.',
  },
  'access.writeEmail': {
    ar: 'اكتب الإيميل.',
    en: 'Write the email.',
  },
  'access.emailAdded': {
    ar: 'الإيميل اتضاف. أول دخول ليه هيحدد كلمة السر.',
    en: 'The email was added. The first sign-in sets the password.',
  },
  'access.emailFailed': {
    ar: 'الإيميل ماتضافش.',
    en: 'The email was not added.',
  },
  'access.allowanceFailed': {
    ar: 'الحد ماتحفظش.',
    en: 'The limit was not saved.',
  },
  'access.accountDeleted': {
    ar: 'الحساب اتشال خالص.',
    en: 'The account was removed.',
  },
  'access.accountDeleteFailed': {
    ar: 'الحساب ماتشالش.',
    en: 'The account was not removed.',
  },
  'access.passwordCleared': {
    ar: 'الباسورد اتشال. أول دخول جديد هيحدد واحد.',
    en: 'The password was removed. The next sign-in sets one.',
  },
  'access.passwordClearFailed': {
    ar: 'مقدرتش أشيل الباسورد.',
    en: 'I could not remove the password.',
  },
  'access.revokedNote': {
    ar: 'الصلاحية اتشالت.',
    en: 'Access was revoked.',
  },
  'access.revokeFailed': {
    ar: 'الصلاحية ماتشالتش.',
    en: 'Access was not revoked.',
  },
  'access.reallowFailed': {
    ar: 'الصلاحية ماترجعتش.',
    en: 'Access was not restored.',
  },
  'access.counterInteger': {
    ar: 'الكاونتر لازم يكون رقم صحيح.',
    en: 'The counter has to be a whole number.',
  },
  'access.counterRange': {
    ar: 'الكاونتر لازم يكون من صفر لـ {max}.',
    en: 'The counter has to be between 0 and {max}.',
  },
  'settings.title': {
    ar: 'الإعدادات',
    en: 'Settings',
  },
  'settings.intro': {
    ar: 'اللي هنا هو اللي البناء بيمشي عليه، مش اقتراح. الحفظ بيمسك الصف كله مرة واحدة.',
    en: 'What is here is what a build follows, not a suggestion. Saving takes the whole row at once.',
  },
  'settings.reading': {
    ar: 'بنقرا الإعدادات…',
    en: 'Reading the settings…',
  },
  'settings.whoReads': {
    ar: 'مين بيقرا',
    en: 'Who reads',
  },
  'settings.readersHint': {
    ar: 'القراءة المحلية بتشتغل دايمًا. لو «محلي بس» شغال، مفيش مزود بيتنادى مهما كان مفتوح - القرار ده بيكسب على أي مفتاح.',
    en: 'The local reader always runs. If «local only» is on, no provider is called however open it is - that decision wins over any key.',
  },
  'settings.localOnly': {
    ar: 'قراءة محلية بس',
    en: 'The local reader only',
  },
  'settings.localOnlyOn': {
    ar: '«محلي بس» شغال، فالمزودين مش هيتنادوا حتى لو مفتوحين.',
    en: '«Local only» is on, so the providers are not called even when they are open.',
  },
  'settings.limits': {
    ar: 'الحدود',
    en: 'Limits',
  },
  'settings.sampleSize': {
    ar: 'عدد المنتجات في الجدول',
    en: 'Products in the table',
  },
  'settings.cacheHours': {
    ar: 'مدة الكاش بالساعات',
    en: 'Cache duration in hours',
  },
  'settings.cachePlaceholder': {
    ar: 'سيبه فاضي للافتراضي',
    en: 'Leave it empty for the default',
  },
  'settings.cacheHint': {
    ar: '{range}. فاضي يعني الافتراضي: {default} ساعة.',
    en: '{range}. Empty means the default: {default}.',
  },
  'settings.countEmpty': {
    ar: 'البحث الفاضي بيتحسب من الاستخدام',
    en: 'An empty search counts against usage',
  },
  'settings.saving': {
    ar: 'بنحفظ…',
    en: 'Saving…',
  },
  'settings.save': {
    ar: 'احفظ',
    en: 'Save',
  },
  'settings.readFailed': {
    ar: 'مقدرتش أقرا الإعدادات.',
    en: 'I could not read the settings.',
  },
  'settings.saved': {
    ar: 'اتحفظت الإعدادات.',
    en: 'The settings were saved.',
  },
  'settings.saveFailed': {
    ar: 'الإعدادات مش اتحفظت.',
    en: 'The settings were not saved.',
  },
  'keys.title': {
    ar: 'مفاتيح البروفايدرز',
    en: 'Provider keys',
  },
  'keys.intro': {
    ar: 'اختار البروفايدر من القائمة، وبعدها الموديل. المفتاح بيتحفظ مشفّر وبيتعرض آخر ٤ حروف بس، والموديل اللي فيه رؤية هو اللي بيقرا صور المنتجات.',
    en: 'Choose the provider from the list, then the model. The key is stored encrypted and only its last four characters are shown, and a model with vision is the one that reads product pictures.',
  },
  'keys.provider': {
    ar: 'البروفايدر',
    en: 'Provider',
  },
  'keys.model': {
    ar: 'الموديل',
    en: 'Model',
  },
  'keys.chooseModel': {
    ar: 'اختار موديل',
    en: 'Choose a model',
  },
  'keys.hasVision': {
    ar: 'فيه رؤية',
    en: 'Has vision',
  },
  'keys.textOnly': {
    ar: 'نص بس',
    en: 'Text only',
  },
  'keys.keyOf': {
    ar: 'مفتاح {name}',
    en: '{name} key',
  },
  'keys.stored': {
    ar: 'محفوظ …{tail}',
    en: 'stored …{tail}',
  },
  'keys.notStored': {
    ar: 'مش متسجل',
    en: 'not stored',
  },
  'keys.lastUpdated': {
    ar: 'آخر تحديث {date}',
    en: 'Last updated {date}',
  },
  'keys.replaceKey': {
    ar: 'استبدل المفتاح',
    en: 'Replace the key',
  },
  'keys.pickHint': {
    ar: 'الاختيار بيتحفظ على طول. لو الموديل المختار مالوش رؤية، الدور يتساب والملفوف تطلع بالاسم والنص بس.',
    en: 'The choice is saved straight away. If the chosen model has no vision, the turn is skipped and the packs come out with the name and text only.',
  },
  'keys.rolePrimary': {
    ar: 'الأساسي',
    en: 'Primary',
  },
  'keys.roleBackup': {
    ar: 'الاحتياطي',
    en: 'Backup',
  },
  'keys.problemNotFound': {
    ar: 'الموديل المختار مش موجود عند البروفايدر (404). اختار موديل تاني من هنا، والبناء الجاي هيقرا الصور.',
    en: 'The chosen model is not at the provider (404). Choose another model here, and the next build reads the pictures.',
  },
  'keys.problemNoAnswer': {
    ar: 'آخر بناء جرّب يقرا الصور، الموديل مردش. الملفات بتتعمل من نص البوستات لحد ما المشكلة تتظبط — التفاصيل في اللوج.',
    en: 'The last build tried to read pictures and the model did not answer. Files are made from the post text until this is fixed - the details are in the log.',
  },
  'keys.dialogTitle': {
    ar: 'تستبدل مفتاح {name}؟',
    en: 'Replace the {name} key?',
  },
  'keys.newKey': {
    ar: 'المفتاح الجديد',
    en: 'The new key',
  },
  'keys.keyPlaceholder': {
    ar: 'الصق مفتاح جديد',
    en: 'Paste a new key',
  },
  'keys.replaceHint': {
    ar: 'المفتاح القديم مش بيرجع تاني، أي ملف منتجات هيتعمل بعد كده هيستخدم المفتاح الجديد. والملفات اللي اتعملت خلاص مش بتتأثر.',
    en: 'The old key does not come back; any pack made after this uses the new key. Packs already made are unaffected.',
  },
  'keys.leave': {
    ar: 'سيبها',
    en: 'Leave it',
  },
  'keys.readFailed': {
    ar: 'مقدرتش أقرأ المفاتيح المحفوظة.',
    en: 'I could not read the stored keys.',
  },
  'keys.modelSavedVision': {
    ar: 'الموديل اتحفظ. بيقرا الصور، فملف المنتجات هيستخدمه.',
    en: 'The model was saved. It reads pictures, so the pack will use it.',
  },
  'keys.modelSavedText': {
    ar: 'الموديل اتحفظ. مش بيقرا صور، فملف المنتجات هيتعمل بالاسم والنص بس.',
    en: 'The model was saved. It does not read pictures, so the pack is made from the name and text only.',
  },
  'keys.modelFailed': {
    ar: 'الموديل ماتحفظش.',
    en: 'The model was not saved.',
  },
  'keys.pasteFirst': {
    ar: 'الصق المفتاح الجديد الأول.',
    en: 'Paste the new key first.',
  },
  'keys.keyReplaced': {
    ar: 'المفتاح اتستبدل. اللي بيتعرض آخر ٤ حروف بس.',
    en: 'The key was replaced. Only the last four characters are shown.',
  },
  'keys.keyFailed': {
    ar: 'المفتاح ماتحفظش.',
    en: 'The key was not saved.',
  },
  'email.title': {
    ar: 'إيميل النظام',
    en: 'System email',
  },
  'email.intro': {
    ar: 'الإيميل ده هو اللي بيبعت روابط استعادة كلمة المرور. اختار طريقة الإرسال الأول، والباسورد أو التوكن بيتحفظ مشفّر وبيتعرض آخر ٤ حروف بس، ومش بيرجع بتقرير تاني بعد الحفظ.',
    en: 'This is the address that sends password-reset links. Choose how it sends first; the password or token is stored encrypted and only its last four characters are shown, and it does not come back in a report after saving.',
  },
  'email.method': {
    ar: 'طريقة الإرسال',
    en: 'How it sends',
  },
  'email.smtpValue': {
    ar: 'SMTP — سيرفر وبورت ومستخدم وباسورد',
    en: 'SMTP - a server, a port, a user and a password',
  },
  'email.tokenValue': {
    ar: 'API token — زي Brevo، توكن بس',
    en: 'API token - like Brevo, a token only',
  },
  'email.smtpHint': {
    ar: 'سيرفر وبورت ومستخدم وباسورد',
    en: 'A server, a port, a user and a password',
  },
  'email.tokenHint': {
    ar: 'زي Brevo — توكن بس',
    en: 'Like Brevo - a token only',
  },
  'email.host': {
    ar: 'السيرفر',
    en: 'Server',
  },
  'email.port': {
    ar: 'البورت',
    en: 'Port',
  },
  'email.user': {
    ar: 'المستخدم',
    en: 'User',
  },
  'email.password': {
    ar: 'الباسورد',
    en: 'Password',
  },
  'email.token': {
    ar: 'التوكن',
    en: 'Token',
  },
  'email.stored': {
    ar: 'محفوظ {tail}',
    en: 'stored {tail}',
  },
  'email.notStored': {
    ar: 'مش متسجل',
    en: 'not stored',
  },
  'email.pastePassword': {
    ar: 'الصق باسورد جديد',
    en: 'Paste a new password',
  },
  'email.pasteToken': {
    ar: 'الصق توكن جديد',
    en: 'Paste a new token',
  },
  'email.replacePassword': {
    ar: 'استبدل الباسورد',
    en: 'Replace the password',
  },
  'email.replaceToken': {
    ar: 'استبدل التوكن',
    en: 'Replace the token',
  },
  'email.fromAddress': {
    ar: 'الإيميل اللي بيتبعت منه',
    en: 'The address it sends from',
  },
  'email.templateLink': {
    ar: 'عدّل إيميل استعادة كلمة المرور',
    en: 'Edit the password-reset email',
  },
  'email.footHint': {
    ar: 'التغيير بيسري على الروابط اللي هتتبعت بعد الحفظ.',
    en: 'The change applies to links sent after saving.',
  },
  'email.save': {
    ar: 'احفظ الإعدادات',
    en: 'Save the settings',
  },
  'email.lastSent': {
    ar: 'آخر إيميل خرج من النظام: {subject} لـ {recipient} — {when}',
    en: 'The last email that left the system: {subject} to {recipient} - {when}',
  },
  'email.noLastSent': {
    ar: 'مفيش إيميل خرج من النظام لسه.',
    en: 'No email has left the system yet.',
  },
  'email.readFailed': {
    ar: 'مقدرتش أقرأ إعدادات الإيميل.',
    en: 'I could not read the email settings.',
  },
  'email.saved': {
    ar: 'الإعدادات اتحفظت. التغيير بيسري على الروابط اللي هتتبعت بعد كده.',
    en: 'The settings were saved. The change applies to links sent after this.',
  },
  'email.pastePasswordFirst': {
    ar: 'الصق الباسورد الجديد الأول.',
    en: 'Paste the new password first.',
  },
  'email.pasteTokenFirst': {
    ar: 'الصق التوكن الجديد الأول.',
    en: 'Paste the new token first.',
  },
  'email.passwordReplaced': {
    ar: 'الباسورد اتستبدل. اللي بيتعرض آخر ٤ حروف بس.',
    en: 'The password was replaced. Only the last four characters are shown.',
  },
  'email.tokenReplaced': {
    ar: 'التوكن اتستبدل. اللي بيتعرض آخر ٤ حروف بس.',
    en: 'The token was replaced. Only the last four characters are shown.',
  },
  'email.saveFailed': {
    ar: 'الإعدادات ماتحفظتش.',
    en: 'The settings were not saved.',
  },
  'email.defaultName': {
    ar: 'الإيميل الأساسي',
    en: 'Main email',
  },
  'table.widerThanScreen': {
    ar: 'الجدول أوسع من الشاشة، اسحبه أفقيًا عشان تشوف باقي الأعمدة.',
    en: 'The table is wider than the screen; drag it sideways to see the rest of the columns.',
  },
  'directory.title': { ar: 'الدليل', en: 'Directory' },
  'directory.intro': {
    ar: 'كل مورد، وظهوره، وكل مصدر بحالته. القفل هنا مش على الشاشة بس: البناء بيسأل الدليل قبل ما يبدأ، فمورد مقفول أو مصدر مرفوض أو موقوف مش هيتقرأ.',
    en: 'Every supplier, how visible it is, and every source with its state. The lock here is not only on the screen: a build asks the directory before it starts, so a closed supplier, a denied source or a paused one is not read.',
  },
  'directory.showAll': { ar: 'وريني الكل', en: 'Show everything' },
  'directory.visibleOnly': { ar: 'الظاهر بس', en: 'Visible only' },
  'directory.refresh': { ar: 'حدّث', en: 'Refresh' },
  'directory.empty': { ar: 'مفيش موردين في الدليل لسه.', en: 'There are no suppliers in the directory yet.' },
  'directory.colSupplier': { ar: 'المورد', en: 'Supplier' },
  'directory.colVisibility': { ar: 'الظهور', en: 'Visibility' },
  'directory.colSources': { ar: 'المصادر', en: 'Sources' },
  'directory.colActions': { ar: 'إجراءات', en: 'Actions' },
  'directory.visible': { ar: 'ظاهر', en: 'Visible' },
  'directory.closed': { ar: 'مقفول', en: 'Closed' },
  'directory.noSources': { ar: 'مفيش مصادر', en: 'No sources' },
  'directory.expiredByItself': { ar: 'الصلاحية خلصت لوحدها، مش حد وقّفها', en: 'it ran out on its own; nobody stopped it' },
  'directory.changeState': { ar: 'تغيير حالة {kind}', en: 'Change the state of {kind}' },
  'directory.restoreVisibility': { ar: 'رجّع ظهور المورد', en: 'Show the supplier again' },
  'directory.closeSupplier': { ar: 'اقفل المورد', en: 'Close the supplier' },
  'directory.expiry': { ar: 'آخر يوم للصلاحية (اختياري)', en: 'Last day of the permission (optional)' },
  'directory.day': { ar: 'اليوم', en: 'Day' },
  'directory.month': { ar: 'الشهر', en: 'Month' },
  'directory.year': { ar: 'السنة', en: 'Year' },
  'directory.expiryEnds': { ar: 'الصلاحية بتنتهي آخر يوم {date}.', en: 'The permission ends on the last day of {date}.' },
  'directory.expiryHint': {
    ar: 'سيبها فاضية لو الصلاحية مفتوحة من غير تاريخ. لو حددت يوم، المصدر بيقف لوحده بعده، ومش محتاج حد يفتكر يوقفه.',
    en: 'Leave it empty if the permission is open with no end date. If you pick a day, the source stops on its own after it, and nobody has to remember to stop it.',
  },
  'directory.reauthorising': {
    ar: 'المصدر ده متسحوب. اللي جاي مش تعديل: ده تصريح جديد بيتسجل في السجل كإعادة تصريح، فاكتب السبب اللي بيسنده.',
    en: 'This source is withdrawn. What comes next is not an edit: it is a new permission, recorded in the trail as a re-authorisation, so write the reason that supports it.',
  },
  'directory.revoking': { ar: 'السحب مش بيترجع لوحده، ومش بيترجع بزرار عادي بعد كده.', en: 'A withdrawal does not undo itself, and it does not come back with an ordinary button after this.' },
  'directory.reason': { ar: 'السبب', en: 'Reason' },
  'directory.reasonPlaceholder': { ar: 'ليه بتعمل التغيير ده؟', en: 'Why are you making this change?' },
  'directory.confirm': { ar: 'أكد', en: 'Confirm' },
  'directory.cancel': { ar: 'إلغاء', en: 'Cancel' },
  'directory.trailTitle': { ar: 'سجل التغييرات — {title}', en: 'The trail of changes — {title}' },
  'directory.noTrail': { ar: 'مفيش تغييرات مسجلة.', en: 'No changes are recorded.' },
  'directory.close': { ar: 'اقفل', en: 'Close' },
  'directory.reauthorise': { ar: 'رجّع بصلاحية جديدة', en: 'Restore with a new permission' },
  'directory.renew': { ar: 'جدّد', en: 'Renew' },
  'directory.revoke': { ar: 'اسحب', en: 'Withdraw' },
  'directory.accept': { ar: 'اقبل', en: 'Allow' },
  'directory.deny': { ar: 'ارفض', en: 'Deny' },
  'directory.pause': { ar: 'وقّف', en: 'Pause' },
  'directory.restore': { ar: 'رجّع', en: 'Restore' },
  'directory.closeIt': { ar: 'اقفله', en: 'Close it' },
  'directory.showAgain': { ar: 'رجّع ظهوره', en: 'Show it again' },
  'directory.trail': { ar: 'السجل', en: 'Trail' },
  'directory.readFailed': { ar: 'مقدرتش أقرأ الدليل.', en: 'I could not read the directory.' },
  'directory.changeFailed': { ar: 'التغيير متمش.', en: 'The change did not go through.' },
  'directory.trailFailed': { ar: 'مقدرتش أقرأ السجل.', en: 'I could not read the trail.' },
  'directory.expiryParts': {
    ar: 'اكتب اليوم والشهر والسنة كلهم، أو سيبهم فاضيين لو الصلاحية من غير تاريخ.',
    en: 'Give the day, the month and the year, or leave all three empty if the permission has no end date.',
  },
  'directory.noteReauthorised': { ar: 'المصدر رجع بصلاحية جديدة، والسجل فيه إنها إعادة تصريح.', en: 'The source is back with a new permission, and the trail records it as a re-authorisation.' },
  'directory.noteSourceChanged': { ar: 'حالة المصدر اتغيرت.', en: 'The source state changed.' },
  'directory.noteShown': { ar: 'المورد بقى ظاهر.', en: 'The supplier is visible now.' },
  'directory.noteHidden': { ar: 'المورد اتقفل، ومش هينفع نبني منه.', en: 'The supplier is closed, and nothing can be built from it.' },
  'directory.statusQualified': { ar: 'مقبول', en: 'Allowed' },
  'directory.statusDenied': { ar: 'مرفوض', en: 'Denied' },
  'directory.statusPaused': { ar: 'موقوف', en: 'Paused' },
  'directory.statusExpired': { ar: 'صلاحيته خلصت', en: 'Ran out' },
  'directory.statusRevoked': { ar: 'اتسحب', en: 'Withdrawn' },
  'directory.statusProposed': { ar: 'مقترح', en: 'Proposed' },
  'directory.until': { ar: 'لحد {date}', en: 'until {date}' },
  'directory.kindWebsite': { ar: 'موقع', en: 'Website' },
  'directory.kindManual': { ar: 'إدخال يدوي', en: 'Typed by hand' },
  'directory.kindFile': { ar: 'ملف', en: 'File' },
  'directory.kindChannel': { ar: 'قناة تلجرام', en: 'Telegram channel' },
  'directory.actionAdded': { ar: 'مصدر اتضاف', en: 'a source was added' },
  'directory.actionQualified': { ar: 'مصدر اتقبل', en: 'a source was allowed' },
  'directory.actionDenied': { ar: 'مصدر اترفض', en: 'a source was denied' },
  'directory.actionPaused': { ar: 'مصدر اتوقف', en: 'a source was paused' },
  'directory.actionExpired': { ar: 'صلاحية المصدر خلصت', en: 'a source ran out' },
  'directory.actionRevoked': { ar: 'مصدر اتسحب', en: 'a source was withdrawn' },
  'directory.actionReauthorised': { ar: 'مصدر رجع بصلاحية جديدة', en: 'a source came back with a new permission' },
  'directory.actionShown': { ar: 'المورد بقى ظاهر', en: 'the supplier became visible' },
  'directory.actionHidden': { ar: 'المورد اتقفل', en: 'the supplier was closed' },
  'suppliers.title': { ar: 'الموردين', en: 'Suppliers' },
  'suppliers.intro': {
    ar: 'قنوات تلجرام موردين، كل واحدة بعنوان وتصنيف. دور بالاسم أو بالتصنيف، أو بدّل على مواقع الموردين.',
    en: 'Telegram channels from suppliers, each with a title and a category. Search by name or category, or switch to supplier websites.',
  },
  'suppliers.telegramTab': { ar: 'قنوات تلجرام', en: 'Telegram channels' },
  'suppliers.websiteTab': { ar: 'مواقع موردين', en: 'Supplier websites' },
  'suppliers.searchPlaceholder': { ar: 'دور بالاسم أو التصنيف', en: 'Search by name or category' },
  'suppliers.emptySearch': { ar: 'مفيش مورد بالاسم أو التصنيف ده.', en: 'No supplier has that name or category.' },
  'suppliers.empty': { ar: 'مفيش موردين هنا لسه.', en: 'There are no suppliers here yet.' },
  'suppliers.add': { ar: 'ضيف مورد', en: 'Add a supplier' },
  'suppliers.openPage': { ar: 'افتح الصفحة', en: 'Open the page' },
  'suppliers.openSite': { ar: 'افتح الموقع', en: 'Open the site' },
  'suppliers.download': { ar: 'نزّل البيانات', en: 'Download data' },
  'suppliers.contacts': { ar: 'تواصل', en: 'Contacts' },
  'suppliers.closeContacts': { ar: 'اقفل التواصل', en: 'Close the contacts' },
  'suppliers.contactsRegion': { ar: 'وسائل التواصل', en: 'Ways to reach them' },
  'suppliers.readingContacts': { ar: 'بنقرا وسائل التواصل…', en: 'Reading the ways to reach them…' },
  'suppliers.neverRead': {
    ar: 'لسه مفيش قراءة لصفحة المورد، فمفيش وسيلة تواصل نعرضها. أول قراءة تجيب اللي الصفحة ناشراه.',
    en: 'This supplier page has not been read yet, so there is no way to reach them to show. The first read brings what the page publishes.',
  },
  'suppliers.noContacts': { ar: 'المورد ده اتقرا، ومش ناشر أي وسيلة تواصل.', en: 'This supplier was read, and publishes no way to reach them.' },
  'suppliers.copy': { ar: 'انسخ', en: 'Copy' },
  'suppliers.copied': { ar: 'اتنسخ', en: 'Copied' },
  'suppliers.open': { ar: 'افتح', en: 'Open' },
  'suppliers.noLink': { ar: 'مفيش لينك', en: 'No link' },
  'suppliers.composeLabel': { ar: 'اكتب رسالة للمورد', en: 'Write a message to the supplier' },
  'suppliers.composePlaceholder': {
    ar: 'مثال: عايز أعرف سعر كرتونة الشامبو والتسليم إمتى',
    en: 'For example: I want to know the price of a carton of shampoo and when it delivers',
  },
  'suppliers.composing': { ar: 'بنجهز الرسالة…', en: 'Preparing the message…' },
  'suppliers.composeReady': {
    ar: 'اللينك بيفتح المحادثة والرسالة مكتوبة، والإرسال من عندك هناك.',
    en: 'The link opens the conversation with the message written in it, and you send it from there.',
  },
  'suppliers.sendOn': { ar: 'ابعت على', en: 'Send on' },
  'suppliers.noCompose': {
    ar: 'مفيش وسيلة تواصل من اللي المورد ناشره بتاخد رسالة.',
    en: 'None of the ways this supplier publishes can carry a message.',
  },
  'suppliers.reading': { ar: 'القراءة:', en: 'Read:' },
  'suppliers.source': { ar: 'المصدر:', en: 'Source:' },
  'suppliers.notRecorded': { ar: 'مش مسجل', en: 'Not recorded' },
  'suppliers.cost': {
    ar: 'التنزيل بياخد ١ من رصيد التنزيلات، وفاضل لك {left}.',
    en: 'A download takes 1 from your download balance, and you have {left} left.',
  },
  'suppliers.costUnknown': { ar: 'التنزيل بياخد ١ من رصيد التنزيلات.', en: 'A download takes 1 from your download balance.' },
  'suppliers.downloadTitle': { ar: 'تنزيل بيانات {title}؟', en: 'Download the data for {title}?' },
  'suppliers.downloadBody': {
    ar: 'بنجهز كل بيانات المورد في ملف واحد، والملف بيتنزل على الجهاز. التنزيل بياخد ١ من رصيد التنزيلات، ويتبقى لك {left}.',
    en: 'Every one of this supplier rows goes into one file, and the file comes down to your machine. A download takes 1 from your download balance, leaving you {left}.',
  },
  'suppliers.downloadBodyUnknown': {
    ar: 'بنجهز كل بيانات المورد في ملف واحد، والملف بيتنزل على الجهاز. التنزيل بياخد ١ من رصيد التنزيلات، والباقي بيتخصم لما الملفات تجهز.',
    en: 'Every one of this supplier rows goes into one file, and the file comes down to your machine. A download takes 1 from your download balance, and the rest comes off when the files are ready.',
  },
  'suppliers.downloadConfirm': { ar: 'نزّل', en: 'Download' },
  'suppliers.downloadCancel': { ar: 'سيبها', en: 'Leave it' },

  'results.title': { ar: 'النتائج', en: 'Results' },
  'results.intro': {
    ar: 'كل اللي اتقرا من مصادرك، بالسعر ومصدره. الفلاتر بتضيّق في قاعدة البيانات، مش في الصفحة.',
    en: 'Everything read from your sources, with its price and where it came from. The filters narrow the search in the database, not on the page.',
  },
  'results.name': { ar: 'الاسم', en: 'Name' },
  'results.namePlaceholder': { ar: 'اسم المنتج', en: 'Product name' },
  'results.supplier': { ar: 'المورد', en: 'Supplier' },
  'results.supplierPlaceholder': { ar: 'رقم المورد', en: 'Supplier number' },
  'results.category': { ar: 'التصنيف', en: 'Category' },
  'results.code': { ar: 'الكود', en: 'Code' },
  'results.unit': { ar: 'الوحدة', en: 'Unit' },
  'results.unitPlaceholder': { ar: 'كرتونة، قطعة…', en: 'Carton, piece…' },
  'results.price': { ar: 'السعر', en: 'Price' },
  'results.priceFrom': { ar: 'من', en: 'From' },
  'results.priceTo': { ar: 'إلى', en: 'To' },
  'results.search': { ar: 'دوّر', en: 'Search' },
  'results.searching': { ar: 'بنبحث…', en: 'Searching…' },
  'results.clearFilters': { ar: 'امسح الفلاتر', en: 'Clear the filters' },
  'results.unlinked': {
    ar: 'في {n} صفوف في حسابك لسه مش مربوطة بمنتج، وفلتر الاسم أو التصنيف بيدوّر جوه المنتج، فالصفوف دي مش ظاهرة هنا. امسح فلتر الاسم أو التصنيف تشوفها.',
    en: '{n} rows in your account are not linked to a product yet, and the name or category filter searches inside the product, so those rows are not shown here. Clear the name or category filter to see them.',
  },
  'results.tryAgain': { ar: 'حاول تاني', en: 'Try again' },
  'results.loading': { ar: 'بنقرا النتائج…', en: 'Reading the results…' },
  'results.emptyFiltered': { ar: 'مفيش حاجة مطابقة للفلاتر دي. وسّع الفلاتر أو امسحها.', en: 'Nothing matches these filters. Widen them or clear them.' },
  'results.emptyStored': { ar: 'مفيش صفوف متخزنة لسه: أول ما تبني ملف، صفوفه تظهر هنا.', en: 'No rows are stored yet: as soon as you build a file, its rows appear here.' },
  'results.more': {
    ar: 'في أكتر من {n} نتيجة، وده اللي معروض منها. ضيّق الفلاتر (المورد، التصنيف، أو السعر) عشان تشوف اللي محتاجه.',
    en: 'There are more than {n} results, and this is what is shown. Narrow the filters (supplier, category or price) to see what you need.',
  },
  'results.compareHint': {
    ar: 'اختار من صفّين لـ {n} صفوف، وشوفهم جنب بعض بنفس الوحدة والقراءة والمصدر.',
    en: 'Pick from two to {n} rows and see them side by side in the same unit, reading and source.',
  },
  'results.selected': { ar: '{n} مختار', en: '{n} picked' },
  'results.compare': { ar: 'قارن المختار', en: 'Compare the picked' },
  'results.comparing': { ar: 'بنقارن…', en: 'Comparing…' },
  'results.clearSelection': { ar: 'امسح الاختيار', en: 'Clear the selection' },
  'results.pickColumn': { ar: 'مقارنة', en: 'Compare' },
  'results.product': { ar: 'المنتج', en: 'Product' },
  'results.stock': { ar: 'المخزون', en: 'Stock' },
  'results.reading': { ar: 'القراءة', en: 'Reading' },
  'results.source': { ar: 'المصدر', en: 'Source' },
  'results.picture': { ar: 'صورة', en: 'Picture' },
  'results.contact': { ar: 'كلّم المورد', en: 'Message the supplier' },
  'results.noName': { ar: 'بدون اسم', en: 'No name' },
  'results.unknown': { ar: 'مش معروف', en: 'Not known' },
  'results.noLink': { ar: 'مفيش لينك', en: 'No link' },
  'results.available': { ar: 'متاح', en: 'Available' },
  'results.compareTitle': { ar: 'المقارنة', en: 'Comparison' },
  'results.missing': { ar: '{n} من الصفوف اللي اخترتها مش موجودة في حسابك، فمش في المقارنة.', en: '{n} of the rows you picked are not in your account, so they are not in the comparison.' },
  'results.fact': { ar: 'البيان', en: 'Fact' },
  'results.pictureDialog': { ar: 'صورة المنتج', en: 'The product picture' },
  'results.noPicture': {
    ar: 'مفيش صورة محفوظة للصف ده. الصور بتتحفظ لما ترفعها بنفسك أو تجيبها من ملف صور.',
    en: 'No picture is stored for this row. Pictures are stored when you upload one yourself or bring one from a picture file.',
  },
  'results.zoom': { ar: 'كبّر', en: 'Larger' },
  'results.shrink': { ar: 'صغّر', en: 'Smaller' },
  'results.downloadPicture': { ar: 'نزّل الصورة', en: 'Download the picture' },
  'results.close': { ar: 'اقفل', en: 'Close' },
  'results.contactDialog': { ar: 'مراسلة المورد', en: 'Message the supplier' },
  'results.message': { ar: 'الرسالة', en: 'The message' },
  'results.refreshLinks': { ar: 'حدّث الروابط', en: 'Refresh the links' },
  'results.copyMessage': { ar: 'انسخ الرسالة', en: 'Copy the message' },
  'results.copied': { ar: 'اتنسخت', en: 'Copied' },
  'results.preparingLinks': { ar: 'بنجهّز الروابط…', en: 'Preparing the links…' },
  'results.contactsFailed': { ar: 'مقدرتش أقرأ جهات الاتصال. جرّب تاني.', en: 'I could not read the contacts. Try again.' },
  'results.noContacts': {
    ar: 'المورد ده مالوش جهة اتصال مسجلة. سجّلها من صفحة الموردين الأول.',
    en: 'This supplier has no recorded contact. Record one from the suppliers page first.',
  },
  'results.openChannel': { ar: 'افتح بالقناة', en: 'Open in the channel' },
  'results.contactNote': {
    ar: 'الرسالة جاهزة، والمنتج بيتبعت بالمصدر بتاعه. مفيش حاجة بتتبعت من هنا: القناة بتفتح والرسالة جوّاها، وإنت اللي بتبعت.',
    en: 'The message is ready, and the product goes with its source. Nothing is sent from here: the channel opens with the message in it, and you send it.',
  },
  'results.noReading': { ar: 'مفيش قراءة مسجلة', en: 'No reading on record' },
  'results.selectFor': { ar: 'اختار {name} للمقارنة', en: 'Pick {name} to compare' },
  'results.loadFailed': { ar: 'مش قادرين نقرا النتائج دلوقتي.', en: 'We cannot read the results right now.' },
  'results.compareFailed': { ar: 'مش قادرين نعمل المقارنة دلوقتي.', en: 'We cannot make the comparison right now.' },
  'results.contactsReadFailed': { ar: 'مقدرتش أقرأ جهات الاتصال.', en: 'I could not read the contacts.' },

  'pack.title': { ar: 'استخراج المنتجات', en: 'Extract products' },
  'pack.intro': {
    ar: 'اكتب اسم قناة تلجرام بدون @، أو الصق لينك متجر. هيطلع لك ملف المنتجات في وورد وPDF بنفس التصميم.',
    en: 'Type a Telegram channel without the @, or paste a store link. You get the product file in Word and PDF, in the same design.',
  },
  'pack.storeLink': { ar: 'لينك المتجر', en: 'Store link' },
  'pack.sourcePlaceholder': { ar: '@channel أو https://www.example.com', en: '@channel or https://www.example.com' },
  'pack.channelOrStore': { ar: 'اسم القناة أو لينك المتجر', en: 'Channel name or store link' },
  'pack.days': { ar: 'عدد الأيام', en: 'Days' },
  'pack.counting': { ar: 'بنجيب العدد…', en: 'Counting…' },
  'pack.countPosts': { ar: 'اعرف عدد بوستات المدة', en: 'Count the posts in that period' },
  'pack.readPictures': {
    ar: 'اقرا الصور (أبطأ، بس بيجيب الأسماء والأكواد من الصور)',
    en: 'Read the pictures (slower, but it takes names and codes from them)',
  },
  'pack.localUnavailable': {
    ar: 'القراءة المحلية مش متاحة على الجهاز ده دلوقتي. اختار القراءة السحابية، أو كلّم الأدمن يظبطها.',
    en: 'Local reading is not available on this machine right now. Choose cloud reading, or ask the admin to set it up.',
  },
  'pack.extract': { ar: 'استخرج المنتجات', en: 'Extract products' },
  'pack.starting': { ar: 'بنبدأ…', en: 'Starting…' },
  'pack.stop': { ar: 'وقّف', en: 'Stop' },
  'pack.attemptsLeft': { ar: 'محاولة من', en: 'of' },
  'pack.attemptsWord': { ar: 'فاضل لك', en: 'attempts left' },
  'pack.ownerNoLimit': { ar: 'حساب المالك مالهوش حد في المحاولات', en: 'The owner account has no attempt limit' },
  'pack.buildAgain': { ar: 'ابدأ البناء تاني', en: 'Start the build again' },
  'pack.readBy': { ar: 'الملف ده اتعمله قراءة بـ', en: 'This file was read by' },
  'pack.modelSilent': { ar: 'الموديل مردش:', en: 'The model did not answer:' },
  'pack.localRead': { ar: 'الملف ده اتعمل بالقراءة المحلية.', en: 'This file was built with local reading.' },
  'pack.fromCache': {
    ar: 'الملفات دي من الكاش — القناة مفيش فيها جديد من آخر مرة.',
    en: 'These files are from the cache - the channel has nothing new since last time.',
  },
  'pack.rebuildHint': {
    ar: 'لو عايز نتيجة جديدة بالقراءة الحالية، اضغط «استخرج من جديد» وهيتبني من غير كاش.',
    en: 'For a fresh result with the current reader, press "Rebuild" and it is built without the cache.',
  },
  'pack.rebuildNoCache': { ar: 'استخرج من جديد (من غير كاش)', en: 'Rebuild (no cache)' },
  'pack.nothingUseful': { ar: 'القناة دي مطلعتش حاجة نافعة', en: 'That channel produced nothing usable' },
  'pack.nothingUsefulWhy': {
    ar: 'البوستات اتقرأت، بس مفيش منتج اتكوّن منها. جرّب تزوّد عدد الأيام، أو قناة تانية، أو اقفل قراءة الصور لو القناة بتنشر صور من غير نص.',
    en: 'The posts were read, but no product came out of them. Try more days, another channel, or switch off picture reading if the channel posts pictures without text.',
  },
  'pack.tryAgain': { ar: 'جرّب تاني', en: 'Try again' },
  'pack.expired': { ar: 'اللينك ده انتهت صلاحيته', en: 'That link has expired' },
  'pack.expiredWhy': {
    ar: 'ملفات المنتجات بتتشال بعد المدة المحددة. استخرجها تاني وهتلاقي ملفين جداد.',
    en: 'Product files are removed after the set period. Extract again and you will find two new files.',
  },
  'pack.extractAgain': { ar: 'استخرج المنتجات تاني', en: 'Extract the products again' },
  'pack.picture': { ar: 'الصورة', en: 'Picture' },
  'pack.product': { ar: 'المنتج', en: 'Product' },
  'pack.code': { ar: 'الكود', en: 'Code' },
  'pack.unitPrice': { ar: 'سعر الوحدة', en: 'Unit price' },
  'pack.cartonPrice': { ar: 'سعر الكرتونة', en: 'Carton price' },
  'pack.perCarton': { ar: 'قطع/كرتونة', en: 'Units per carton' },
  'pack.status': { ar: 'الحالة', en: 'Status' },
  'pack.link': { ar: 'الرابط', en: 'Link' },
  'pack.noPicture': { ar: 'من غير صورة', en: 'No picture' },
  'pack.previous': { ar: 'السابق', en: 'Previous' },
  'pack.next': { ar: 'التالي', en: 'Next' },
  'pack.pageOf': { ar: 'صفحة', en: 'Page' },
  'pack.of': { ar: 'من', en: 'of' },
  'pack.previewNote': {
    ar: 'أول ٥٠ صف هنا للمعاينة السريعة؛ الملف الكامل فيه كل الصفوف.',
    en: 'The first 50 rows are here for a quick look; the full file carries every row.',
  },
  'pack.downloadWord': { ar: 'تحميل Word', en: 'Download Word' },
  'pack.downloadPdf': { ar: 'تحميل PDF', en: 'Download PDF' },
  'pack.downloadExcel': { ar: 'تحميل Excel', en: 'Download Excel' },

  'pack.statsLine': {
    ar: '{products} منتج · {posts} بوست اتقرأ · {duplicates} بوست اتلم كتكرار',
    en: '{products} products · {posts} posts read · {duplicates} collapsed as duplicates',
  },

  'pack.periodCount': { ar: 'الفترة دي فيها حوالي {n} بوست', en: 'That period has about {n} posts' },
  'pack.periodBig': {
    ar: 'الفترة دي كبيرة: البناء ممكن ياخد {low}-{high} دقيقة، وانت شايفه شغال خطوة بخطوة.',
    en: 'That period is large: the build may take {low}-{high} minutes, and you watch it run step by step.',
  },
  'pack.periodUnknown': { ar: 'معرفناش نعد بوستات المدة دي.', en: 'We could not count the posts in that period.' },
  'pack.postsRead': { ar: '{n} بوست اتقروا', en: '{n} posts read' },
  'pack.picturesOf': { ar: 'صور {n} من {total}', en: 'pictures {n} of {total}' },
  'pack.pictures': { ar: '{n} صورة', en: '{n} pictures' },
  'pack.products': { ar: '{n} منتج', en: '{n} products' },
  'pack.foundAll': {
    ar: 'البناء لقى {n} منتج، والجدول بيعرضهم كلهم.',
    en: 'The build found {n} products, and the table shows all of them.',
  },
  'pack.foundSample': {
    ar: 'البناء لقى {n} منتج، والجدول بيعرض {shown} منهم بس لأن عدد الصفوف اللي بتتعرض متحدد من الإعدادات، والملف فيه الـ{n} كلهم.',
    en: 'The build found {n} products; the table shows only {shown} of them because the number of rows shown is set in settings, and the file carries all {n}.',
  },
  'pack.providersOff': {
    ar: 'انت قافل المزودين، فالبناء بيقرا محلي بس',
    en: 'You have switched the providers off, so the build reads locally only',
  },
  'pack.providerOffInSettings': { ar: 'المزود مقفول من الإعدادات', en: 'The provider is switched off in settings' },
  'pack.noKey': { ar: 'مفيش مفتاح محفوظ للمزود', en: 'No key is stored for the provider' },
  'pack.keyNoModel': { ar: 'المفتاح موجود بس مفيش موديل متختار', en: 'The key is stored but no model is chosen' },
  'pack.modelNoPictures': { ar: 'الموديل المختار مش بيقرا صور', en: 'The chosen model does not read pictures' },
  'pack.pictureReadFailed': {
    ar: 'قراءة الصور بالموديل مش شغالة دلوقتي، فالملف ده اتعمل من نص البوستات',
    en: 'Reading pictures with the model is not working right now, so this file was built from the posts text',
  },
  'pack.modelPartial': {
    ar: 'الموديل مردش على بعض البوستات، فالصفوف دي جاية من نص البوست',
    en: 'The model did not answer for some posts, so those rows come from the post text',
  },
  'pack.needInput': { ar: 'اكتب اسم القناة أو لينك المتجر الأول.', en: 'Type the channel name or the store link first.' },
  'pack.preparing': {
    ar: 'بنجهز ملف المنتجات… القناة اللي فيها بوستات كتير بتاخد دقيقة أو أكتر.',
    en: 'Preparing the product file… a channel with many posts takes a minute or more.',
  },
  'pack.buildStarted': {
    ar: 'البناء اشتغل. تقدر تتابعه هنا لحد ما يخلص.',
    en: 'The build started. You can follow it here until it finishes.',
  },
  'pack.buildFailed': { ar: 'البناء مبدأش', en: 'The build did not start' },
  'pack.serverSaid': { ar: 'السيرفر رد بـ {status}', en: 'the server answered {status}' },
  'pack.stopped': { ar: 'وقفت البناء.', en: 'You stopped the build.' },
  'pack.fileFallback': { ar: 'ملف المنتجات', en: 'product file' },
  'pack.stageStart': { ar: 'بدأنا', en: 'Started' },
  'pack.logStart': { ar: 'بدأنا — بنجيب القناة', en: 'Started - fetching the channel' },
  'pack.done': { ar: 'خلص. الملفين جاهزين تحت.', en: 'Done. The two files are ready below.' },
  'pack.buildStopped': { ar: 'البناء وقف ومكملش.', en: 'The build stopped before it finished.' },
  'pack.buildNoFile': { ar: 'البناء خلص من غير ملف.', en: 'The build finished without a file.' },
  'pack.neverStarted': {
    ar: 'البناء مبدأش أصلاً — السيرفر مردش على طلب البداية. شوف رسايل السيرفر.',
    en: 'The build never started - the server did not answer the start request. Check the server logs.',
  },
  'pack.noFollowUp': {
    ar: 'مش قادرين نجيب متابعة البناء ({status})',
    en: 'We cannot read the build progress ({status})',
  },



};

const STORAGE_KEY = 'sanfbox.language';

/**
 * Which language the interface is in, and which way it reads.
 *
 * The document's own `lang` and `dir` are set here rather than in the templates, so one flip turns the whole page: every
 * screen inherits the direction, the browser's own controls and text flow follow it, and no screen can end up in English while
 * still laid out right to left. The choice is kept per browser, because a language is a preference a person sets once.
 */
@Injectable({ providedIn: 'root' })
export class LanguageService {
  private readonly current = signal<Language>(this.stored());

  /** The language in use. */
  readonly language = this.current.asReadonly();

  /** True when the interface reads right to left. */
  readonly isArabic = computed(() => this.current() === 'ar');

  /** The direction the document is laid out in. */
  readonly direction = computed<'rtl' | 'ltr'>(() => (this.isArabic() ? 'rtl' : 'ltr'));

  constructor() {
    effect(() => this.apply(this.current()));
  }

  /** Switches the language and keeps the choice. */
  set(language: Language): void {
    this.current.set(language);
  }

  /** The other language, for a control that names what it will switch to. */
  toggle(): void {
    this.set(this.isArabic() ? 'en' : 'ar');
  }

  /**
   * A number in the interface's own digits: Arabic-Indic in Arabic, Western in English. Digits are part of the language a person
   * reads, so they follow it; identifiers - a SKU, a version, a reference - never do, and they are strings rather than numbers
   * everywhere they are printed.
   */
  number(value: number | string | null | undefined): string {
    if (value === null || value === undefined || value === '') {
      return '';
    }

    const text = String(value);
    if (!this.isArabic()) {
      return text;
    }

    return text.replace(/[0-9]/g, (digit) => '٠١٢٣٤٥٦٧٨٩'[Number(digit)]);
  }

  /** One string in the current language, with {placeholders} filled from the values given. */
  t(key: string, values?: Record<string, string | number>): string {
    const entry = STRINGS[key];
    if (!entry) {
      return key;
    }

    let text = this.isArabic() ? entry.ar : entry.en;
    if (values) {
      for (const [name, value] of Object.entries(values)) {
        // A number goes through the same digit rule as every other number on the screen; a string is printed as given.
        text = text.split('{' + name + '}').join(typeof value === 'number' ? this.number(value) : value);
      }
    }

    return text;
  }

  private apply(language: Language): void {
    if (typeof document === 'undefined') {
      return;
    }

    const root = document.documentElement;
    setFormatLanguage(language);
    root.setAttribute('lang', language);
    root.setAttribute('dir', language === 'ar' ? 'rtl' : 'ltr');

    try {
      window.localStorage.setItem(STORAGE_KEY, language);
    } catch {
      // A browser that refuses storage still gets the language for this session; it just will not remember it.
    }
  }

  private stored(): Language {
    if (typeof window === 'undefined') {
      return 'ar';
    }

    try {
      return window.localStorage.getItem(STORAGE_KEY) === 'en' ? 'en' : 'ar';
    } catch {
      return 'ar';
    }
  }
}
