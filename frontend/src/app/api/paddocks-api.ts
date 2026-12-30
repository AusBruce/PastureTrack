import { httpResource, HttpResourceRef } from '@angular/common/http';
import { Injectable } from '@angular/core';

export interface PaddockOption {
  readonly id: number;
  readonly name: string;
}

@Injectable({ providedIn: 'root' })
export class PaddocksApi {
  /** Every paddock. Call from an injection context. */
  optionsResource(): HttpResourceRef<PaddockOption[] | undefined> {
    return httpResource<PaddockOption[]>(() => '/api/v1/paddocks');
  }
}
