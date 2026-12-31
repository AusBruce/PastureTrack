import { httpResource, HttpResourceRef } from '@angular/common/http';
import { Injectable } from '@angular/core';

/** `GET /api/v1/capabilities`: what this server lets a client change. */
export interface Capabilities {
  readonly livestockWrites: boolean;
}

/** Only a clear "yes" from the server counts; how this application was built says nothing. */
export const canWriteLivestock = (
  capabilities: HttpResourceRef<Capabilities | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().livestockWrites;

@Injectable({ providedIn: 'root' })
export class CapabilitiesApi {
  /** Asked afresh by each page that offers a change. Call from an injection context. */
  resource(): HttpResourceRef<Capabilities | undefined> {
    return httpResource<Capabilities>(() => '/api/v1/capabilities');
  }
}
