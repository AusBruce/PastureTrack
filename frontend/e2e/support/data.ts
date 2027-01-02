import { App } from './app';

/** A current animal inside its paddock, with a healthy collar and nothing wrong. */
export interface Herded {
  readonly animal: number;
  readonly identifier: string;
  readonly collar: number;
  readonly device: string;
  readonly paddock: number;
  readonly paddockName: string;
}

/** The nth such animal of the seeded herd, oldest first, so that tests may pick different ones. */
export function healthyAnimal(app: App, nth = 0): Herded {
  return app.one<Herded>(
    `SELECT l.Id AS animal, l.Identifier AS identifier, d.Id AS collar,
            d.DeviceIdentifier AS device, p.Id AS paddock, p.Name AS paddockName
       FROM Livestock l
       JOIN DeviceAssignments w ON w.LivestockId = l.Id AND w.EndedAt IS NULL
       JOIN Devices d ON d.Id = w.DeviceId
       JOIN PaddockAssignments pa ON pa.LivestockId = l.Id AND pa.EndedAt IS NULL
       JOIN Paddocks p ON p.Id = pa.PaddockId
      WHERE l.ArchivedAt IS NULL AND l.LocationStale = 0 AND d.LastBatteryPercent > 60
        AND NOT EXISTS (SELECT 1 FROM Alerts a WHERE a.LivestockId = l.Id AND a.ResolvedAt IS NULL)
        AND NOT EXISTS (SELECT 1 FROM Alerts a WHERE a.DeviceId = d.Id AND a.ResolvedAt IS NULL)
      ORDER BY l.Id LIMIT 1 OFFSET ?`,
    nth,
  );
}

export interface LivestockRecord {
  readonly id: number;
  readonly identifier: string;
  readonly version: number;
}
