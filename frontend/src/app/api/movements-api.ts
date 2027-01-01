import { httpResource, HttpResourceRef } from '@angular/common/http';
import { Injectable } from '@angular/core';
import type { LivestockType } from './livestock-api';

export interface MovementPoint {
  readonly latitude: number;
  readonly longitude: number;
  readonly recordedAt: string;
  readonly deviceId: number;
  readonly deviceIdentifier: string;
  /** Why no line joins this point to the one before it, or null when it does. */
  readonly break: 'Gap' | 'CollarChange' | null;
}

/** `GET /api/v1/livestock/{id}/movements`: one page of readings, oldest first. */
export interface MovementHistory {
  readonly subject: {
    readonly id: number;
    readonly identifier: string;
    readonly name: string | null;
    readonly type: LivestockType;
    readonly archivedAt: string | null;
  };
  readonly timeZone: string;
  readonly from: string;
  readonly to: string;
  /** The range as the farm's clock shows it, `yyyy-MM-ddTHH:mm`. */
  readonly fromLocal: string;
  readonly toLocal: string;
  readonly gapMinutes: number;
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly points: readonly MovementPoint[];
}

export interface MovementRequest {
  readonly id: number;
  /**
   * Farm-local without an offset, or a UTC instant from an earlier answer. Empty for the server's
   * default of the last 24 hours.
   */
  readonly from: string;
  readonly to: string;
  readonly page: number;
}

@Injectable({ providedIn: 'root' })
export class MovementsApi {
  /** A changed request cancels the one before. Call from an injection context. */
  resource(
    request: () => MovementRequest | undefined,
  ): HttpResourceRef<MovementHistory | undefined> {
    return httpResource<MovementHistory>(() => {
      const asked = request();
      if (!asked) {
        return undefined;
      }
      const params: Record<string, string | number> = { page: asked.page };
      if (asked.from) {
        params['from'] = asked.from;
      }
      if (asked.to) {
        params['to'] = asked.to;
      }
      return { url: `/api/v1/livestock/${asked.id.toString()}/movements`, params };
    });
  }
}
