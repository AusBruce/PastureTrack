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

export type Scenario = 'Normal' | 'BoundaryBreach' | 'LowBattery' | 'Offline';

/** Plays a simulator scenario for one collar; all but Offline report at once. */
export async function simulate(app: App, deviceIdentifier: string, scenario: Scenario) {
  const answer = await app.request('POST', '/api/v1/simulator/scenarios', {
    deviceIdentifier,
    scenario,
  });
  if (answer.status !== 200) {
    throw new Error(`Scenario ${scenario} answered ${answer.status.toString()}`);
  }
}

export const openBreaches = (app: App, livestockId: number): number =>
  app.count(
    "Alerts WHERE LivestockId = ? AND Type = 'BoundaryBreach' AND ResolvedAt IS NULL",
    livestockId,
  );

/** Each report walks the animal part of the way back, so report until it is home. */
export async function returnInside(app: App, herded: Herded): Promise<void> {
  for (let step = 0; step < 20 && openBreaches(app, herded.animal) > 0; step++) {
    await simulate(app, herded.device, 'Normal');
  }
  if (openBreaches(app, herded.animal) > 0) {
    throw new Error(`${herded.identifier} did not return inside its paddock.`);
  }
}
