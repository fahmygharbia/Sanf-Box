import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/** One column the reader mapped, so the screen can say which header became which field - and which was ignored. */
export interface ImportColumn {
  index: number;
  header: string;
  field: string;
}

/** Something wrong with the file as a whole: an ambiguous header, an unknown column, an empty sheet. */
export interface ImportFault {
  code: string;
  detail: string;
}

/** Something wrong with one row: the row number, the field, and what is wrong with it. */
export interface ImportRowFault {
  row: number;
  field: string;
  /** The word for the field, from the server's own map: a payload key never reaches a person. */
  fieldLabel: string;
  code: string;
  detail: string;
}

/** One row as the reader read it, before anything is stored. */
export interface ImportRowPreview {
  row: number;
  title: string | null;
  sku: string | null;
  category: string | null;
  unitPrice: string | null;
  cartonPrice: string | null;
  currency: string | null;
  unit: string | null;
  unitsPerCarton: string | null;
  minimumOrder: string | null;
}

/** What a preview or a commit answers: the record, the mapping, the rows and every fault, in full. */
export interface ImportOutcome {
  id: string | null;
  supplierId: string | null;
  source: string;
  fileName: string;
  digest: string;
  alreadyImported: boolean;
  state: string | null;
  rows: number;
  committed: number;
  columns: ImportColumn[];
  faults: ImportFault[];
  rowFaults: ImportRowFault[];
  preview: ImportRowPreview[];
}

/** One import as the list reports it. */
export interface ImportRun {
  id: string;
  source: string;
  fileName: string;
  state: string;
  rows: number;
  faults: number;
  committed: number;
  createdAt: string;
  committedAt: string | null;
}

/**
 * Importing a file the operator already has. Two steps and no shortcut: a preview reads and maps the file without storing
 * anything, and only the commit writes. The server owns every rule - the caps, the header map, the row faults - so this
 * only asks and shows what it is told.
 */
@Injectable({ providedIn: 'root' })
export class ImportsApi {
  private readonly http = inject(HttpClient);

  preview(supplierId: string, file: File): Observable<ImportOutcome> {
    const body = new FormData();
    body.append('supplierId', supplierId);
    body.append('file', file, file.name);
    return this.http.post<ImportOutcome>(`${API_BASE}/imports`, body);
  }

  commit(id: string): Observable<ImportOutcome> {
    return this.http.post<ImportOutcome>(`${API_BASE}/imports/${encodeURIComponent(id)}/commit`, {});
  }

  list(): Observable<ImportRun[]> {
    return this.http.get<ImportRun[]>(`${API_BASE}/imports`);
  }

  /** A product an operator types in, with an optional picture. The same rules a file's row goes through apply here. */
  createProduct(fields: ManualProduct, image: File | null): Observable<ManualProductResult> {
    const body = new FormData();
    for (const [key, value] of Object.entries(fields)) {
      if (value) {
        body.append(key, value);
      }
    }
    if (image) {
      body.append('image', image, image.name);
    }
    return this.http.post<ManualProductResult>(`${API_BASE}/imports/products`, body);
  }

  /** A batch of pictures: each one becomes a product whose name is inferred from its file name. */
  createFromPictures(supplierId: string, files: File[]): Observable<ImportOutcome> {
    const body = new FormData();
    body.append('supplierId', supplierId);
    for (const file of files) {
      body.append('files', file, file.name);
    }
    return this.http.post<ImportOutcome>(`${API_BASE}/imports/pictures`, body);
  }
}

/** The fields a typed product carries, named as the route reads them. */
export interface ManualProduct {
  supplierId: string;
  title: string;
  sku?: string;
  category?: string;
  unitPrice?: string;
  cartonPrice?: string;
  currency?: string;
  unit?: string;
  unitsPerCarton?: string;
  minimumOrder?: string;
}

/** What the typed product answers: the two ids it created, or the faults that stopped it. */
export interface ManualProductResult {
  productId?: string;
  offerId?: string;
  error?: string;
  faults?: ImportFault[];
  rowFaults?: ImportRowFault[];
}
