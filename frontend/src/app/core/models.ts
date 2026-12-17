/** One row of the pack, as the API previews it. */
export interface PackProduct {
  position: number;
  name: string | null;
  sku: string | null;
  unitPrice: string | null;
  cartonPrice: string | null;
  unitsPerCarton: number | null;
  status: string;
  reposts: number;
  /** Where the product's picture is, when the source published one. */
  image: string | null;
  link: string;
}

export interface PackStats {
  products: number;
  postsRead: number;
  duplicatesCollapsed: number;
}

export interface PackSummary {
  id: string;
  /** Which path built these rows: the local OCR path, or the model reading each group. */
  mode: 'ocr' | 'vision';
  /** What actually read the rows: the model's own name, or "local" for the built-in reader. */
  reader?: string;
  /** Why the local reader ran, when it did: local-only, provider-off, no-key, model-not-picked, model-not-vision. */
  readerNote?: string | null;
  /** When this pack was actually built. A cached pack is only useful if its age is on the screen. */
  builtAt?: string;
  /** True when nothing had changed since the last pull and the files came from the cache. */
  cached?: boolean;
  supplier: { title: string; handle: string; url: string };
  stats: PackStats;
  products: PackProduct[];
  docx: string;
  pdf: string;
  xlsx: string;
  /** The name the file arrives with: the source and the day, so a folder of them stays readable. */
  docxName?: string;
  pdfName?: string;
  xlsxName?: string;
}

/** One entry point, two kinds of input: a Telegram handle or a shop's link. */
export interface BuildPackRequest {
  channel?: string;
  store?: string;
  days: number;
  /** How many of the newest posts to read. The build stops there. */
  maxPosts?: number;
  readPictures: boolean;
  /** Ignore any cached pack and build it again from the channel. */
  force?: boolean;
  /** The id this screen made up for this build, so it can watch its progress. */
  buildId?: string;
}

/** One account in the access screen: what it may do and how many tries it has left. */
export interface AccountRow {
  id: string;
  email: string;
  role: 'Owner' | 'Admin' | 'User';
  allowance: number;
  used: number;
  remaining: number;
  hasPassword: boolean;
  isActive: boolean;
  /** When the account last signed in, or null while it never has. */
  lastSignInAt: string | null;
  /** When the account was allowed. */
  createdAt: string | null;
}

/** A provider credential as the admin screen may see it: the masked tail, never the value. */
export interface ProviderCredential {
  provider: string;
  maskedTail: string;
  selectedModel: string | null;
  updatedAt: string;
}

/** One model a provider offers, as the provider itself lists it. */
export interface ProviderModel {
  id: string;
  label: string;
  supportsVision: boolean;
  /** "live" when the provider was asked, "documented" when its list could not be fetched. */
  source: 'live' | 'documented';
}

export interface SaveProviderRequest {
  secret: string;
}

export interface ApiError {
  error?: string;
  /** A name for the failure when the screen shows it as its own panel, such as channel-private. */
  reason?: string | null;
}

/** The path the API will take for the next build, decided by the API itself. */
export interface PackPlan {
  mode: 'ocr' | 'vision';
  /** Which provider serves the vision path, when the mode is vision. */
  provider: string | null;
  /** The model that reads the pictures, when the mode is vision. */
  model: string | null;
}

/** What the local reader can do here, as the API reports it. */
export interface OcrReadiness {
  ready: boolean;
  binaryFound: boolean;
  languages: string[];
  missingLanguages: string[];
  /** "tesseract-not-found", "language-missing", "tesseract-refused", or null when ready. */
  detail: string | null;
}

/** What a running build is doing, as the API reports it. */
export interface BuildProgress {
  stage: string;
  stageLabel: string;
  done: number;
  total: number;
  postsRead: number;
  productsFound: number;
  picturesRead: number;
  picturesTotal: number;
  /** The server's own lines, oldest first: what it was doing, and anything it wanted to warn about. */
  log: { at: string; text: string; kind: 'info' | 'warn' | 'error' | 'done' }[];
  finished: boolean;
  /** running, done, failed, cancelled or stopped, as the server sees it. */
  status?: string;
  /** True when the answer came from the build's stored record rather than from a live build in this process. */
  fromRecord?: boolean;
  /** True when the build is over and starting it again is the obvious next action. */
  canRestart?: boolean;
  /** The finished pack, handed over by the poll instead of by the request that started the build. */
  summary?: PackSummary | null;
  packId?: string | null;
  error: string | null;
  startedAt: string;
}

/** One job as the queue lists it: what it is, where it got to, and why it stopped if it did. */
export interface JobRow {
  id: string;
  kind: string;
  source: string;
  status: string;
  leaseOwner: string | null;
  leaseExpiresAt: string | null;
  attempts: number;
  progress: string | null;
  lastError: string | null;
}
