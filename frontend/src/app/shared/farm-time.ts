import { Pipe, PipeTransform } from '@angular/core';

/**
 * A UTC timestamp as the farm reads its clock, whatever the viewer's own zone, with the zone's
 * abbreviation so that the repeated hour after daylight saving is not ambiguous (BR-012).
 */
@Pipe({ name: 'farmTime' })
export class FarmTimePipe implements PipeTransform {
  transform(utc: string, timeZone: string): string {
    return new Intl.DateTimeFormat('en-AU', {
      timeZone,
      day: 'numeric',
      month: 'long',
      year: 'numeric',
      hour: 'numeric',
      minute: '2-digit',
      timeZoneName: 'short',
    }).format(new Date(utc));
  }
}
