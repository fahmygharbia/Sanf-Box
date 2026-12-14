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
  link: string;
}

export interface PackStats {
  products: number;
  postsRead: number;
  duplicatesCollapsed: number;
}

export interface PackSummary {
  id: string;
  supplier: { title: string; handle: string; url: string };
  stats: PackStats;
  products: PackProduct[];
  docx: string;
  pdf: string;
}

/** One entry point, two kinds of input: a Telegram handle or a shop's link. */
export interface BuildPackRequest {
  channel?: string;
  store?: string;
  days: number;
  readPictures: boolean;
}

export interface ApiError {
  error?: string;
}
