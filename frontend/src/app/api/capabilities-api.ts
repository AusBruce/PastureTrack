import { httpResource, HttpResourceRef } from '@angular/common/http';
import { Injectable } from '@angular/core';

/** `GET /api/v1/capabilities`: what this server lets a client change. */
export interface Capabilities {
  readonly livestockWrites: boolean;
  readonly deviceWrites: boolean;
  readonly assignmentWrites: boolean;
  readonly simulatorControl: boolean;
  readonly paddockWrites: boolean;
  readonly alertWrites: boolean;
  readonly settingsWrites: boolean;
}

/** Only a clear "yes" from the server counts; how this application was built says nothing. */
export const canWriteLivestock = (
  capabilities: HttpResourceRef<Capabilities | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().livestockWrites;

/** As for livestock. A server that does not mention collars does not accept them. */
export const canWriteDevices = (
  capabilities: HttpResourceRef<Partial<Capabilities> | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().deviceWrites === true;

/** Putting collars on animals and taking them off. */
export const canManageAssignments = (
  capabilities: HttpResourceRef<Partial<Capabilities> | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().assignmentWrites === true;

/** Starting and stopping the telemetry simulator and giving it scenarios. */
export const canControlSimulator = (
  capabilities: HttpResourceRef<Partial<Capabilities> | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().simulatorControl === true;

/** Creating, editing and retiring paddocks, and moving animals between them. */
export const canManagePaddocks = (
  capabilities: HttpResourceRef<Partial<Capabilities> | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().paddockWrites === true;

export const canAcknowledgeAlerts = (
  capabilities: HttpResourceRef<Partial<Capabilities> | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().alertWrites === true;

/** Changing the alert thresholds. */
export const canChangeSettings = (
  capabilities: HttpResourceRef<Partial<Capabilities> | undefined>,
): boolean => capabilities.hasValue() && capabilities.value().settingsWrites === true;

@Injectable({ providedIn: 'root' })
export class CapabilitiesApi {
  /** Asked afresh by each page that offers a change. Call from an injection context. */
  resource(): HttpResourceRef<Capabilities | undefined> {
    return httpResource<Capabilities>(() => '/api/v1/capabilities');
  }
}
