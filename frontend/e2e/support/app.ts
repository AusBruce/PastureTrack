import { ChildProcess, execFile, spawn } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { DatabaseSync, SQLInputValue } from 'node:sqlite';
import { promisify } from 'node:util';
import { API_ASSEMBLY, API_PROJECT, WEB_ROOT } from './paths';

const run = promisify(execFile);

export type Environment = Readonly<Record<string, string>>;

export interface Answer<T> {
  readonly status: number;
  readonly body: T;
}

/** A port nothing is listening on, asked of the operating system. */
function freePort(): Promise<number> {
  return new Promise((resolvePort, reject) => {
    const server = createServer();
    server.on('error', reject);
    server.listen(0, '127.0.0.1', () => {
      const address = server.address();
      server.close(() => {
        if (address && typeof address === 'object') {
          resolvePort(address.port);
        } else {
          reject(new Error('No port was given.'));
        }
      });
    });
  });
}

/** A process ended by a signal, as an unhandled .NET exception ends it, has no exit code. */
const hasExited = (process: ChildProcess) =>
  process.exitCode !== null || process.signalCode !== null;

/**
 * The published application on a port of its own, over a database of its own in a temporary
 * directory. The developer's database is never opened: the path is always set here.
 */
export class App {
  private server: ChildProcess | null = null;
  private output: string[] = [];

  private constructor(
    private readonly directory: string,
    private readonly port: number,
    private environment: Environment,
  ) {}

  /** Seeds a new database, then starts. */
  static async create(environment: Environment = {}): Promise<App> {
    const directory = mkdtempSync(join(tmpdir(), 'pasturetrack-e2e-'));
    const app = new App(directory, await freePort(), environment);
    try {
      // Seeding is allowed only in Development, whatever the server will run as.
      await run('dotnet', [API_ASSEMBLY, 'seed'], {
        cwd: API_PROJECT,
        env: { ...app.variables(), ASPNETCORE_ENVIRONMENT: 'Development' },
      });
      await app.start();
      return app;
    } catch (error) {
      await app.dispose();
      throw error;
    }
  }

  get url(): string {
    return `http://127.0.0.1:${this.port.toString()}`;
  }

  get databasePath(): string {
    return join(this.directory, 'farm.db');
  }

  get log(): string {
    return this.output.join('');
  }

  async start(environment?: Environment): Promise<void> {
    this.environment = environment ?? this.environment;
    const server = spawn('dotnet', [API_ASSEMBLY], {
      cwd: API_PROJECT,
      env: this.variables(),
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    this.server = server;
    const keep = (chunk: Buffer) => this.output.push(chunk.toString());
    server.stdout.on('data', keep);
    server.stderr.on('data', keep);

    const deadline = Date.now() + 30_000;
    while (Date.now() < deadline) {
      if (hasExited(server)) {
        throw new Error(`The application stopped while starting:\n${this.log}`);
      }
      try {
        if ((await fetch(`${this.url}/health`)).ok) {
          return;
        }
      } catch {
        // Not listening yet.
      }
      await new Promise((resolveWait) => setTimeout(resolveWait, 100));
    }
    throw new Error(`The application did not become healthy:\n${this.log}`);
  }

  async stop(): Promise<void> {
    const server = this.server;
    this.server = null;
    if (!server || hasExited(server)) {
      return;
    }
    const exited = new Promise((resolveExit) => server.once('exit', resolveExit));
    server.kill('SIGTERM');
    const force = setTimeout(() => server.kill('SIGKILL'), 10_000);
    await exited;
    clearTimeout(force);
  }

  async dispose(): Promise<void> {
    await this.stop();
    rmSync(this.directory, { recursive: true, force: true });
  }

  /**
   * What is wrong with the database itself, whatever was done to it: a damaged file, a broken
   * reference, or two assignment periods that overlap, which no index can forbid.
   */
  integrityProblems(): string[] {
    const overlaps = (table: string, subject: string) =>
      this.count(
        `${table} a JOIN ${table} b ON a.${subject} = b.${subject} AND a.Id < b.Id
         WHERE (b.EndedAt IS NULL OR a.StartedAt < b.EndedAt)
           AND (a.EndedAt IS NULL OR b.StartedAt < a.EndedAt)`,
      ) > 0
        ? [`Overlapping ${table} for one ${subject}`]
        : [];
    return [
      ...this.query<{ integrity_check: string }>('PRAGMA integrity_check')
        .map((row) => row.integrity_check)
        .filter((result) => result !== 'ok'),
      ...this.query('PRAGMA foreign_key_check').map(
        (row) => `Broken reference: ${JSON.stringify(row)}`,
      ),
      ...overlaps('DeviceAssignments', 'DeviceId'),
      ...overlaps('DeviceAssignments', 'LivestockId'),
      ...overlaps('PaddockAssignments', 'LivestockId'),
    ];
  }

  /** What the database holds, read directly. */
  query<T>(sql: string, ...parameters: SQLInputValue[]): T[] {
    const database = new DatabaseSync(this.databasePath, { readOnly: true });
    try {
      database.exec('PRAGMA busy_timeout = 5000');
      return database.prepare(sql).all(...parameters) as T[];
    } finally {
      database.close();
    }
  }

  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- the caller states the row
  one<T>(sql: string, ...parameters: SQLInputValue[]): T {
    const [row] = this.query<T>(sql, ...parameters);
    if (row === undefined) {
      throw new Error(`No row for ${sql}`);
    }
    return row;
  }

  count(sql: string, ...parameters: SQLInputValue[]): number {
    return this.one<{ n: number }>(`SELECT COUNT(*) AS n FROM ${sql}`, ...parameters).n;
  }

  /**
   * Changes a row behind the application's back. Only for preparing what cannot be waited for,
   * such as a collar that has been silent for an hour.
   */
  prepare(sql: string, ...parameters: SQLInputValue[]): void {
    const database = new DatabaseSync(this.databasePath);
    try {
      database.exec('PRAGMA busy_timeout = 5000');
      database.prepare(sql).run(...parameters);
    } finally {
      database.close();
    }
  }

  async request<T = unknown>(method: string, path: string, body?: unknown): Promise<Answer<T>> {
    const response = await fetch(this.url + path, {
      method,
      headers: body === undefined ? {} : { 'content-type': 'application/json' },
      body: body === undefined ? null : JSON.stringify(body),
    });
    const text = await response.text();
    const json = response.headers.get('content-type')?.includes('json') ?? false;
    return { status: response.status, body: (json ? JSON.parse(text) : text) as T };
  }

  async get<T>(path: string): Promise<T> {
    const answer = await this.request<T>('GET', path);
    if (answer.status !== 200) {
      throw new Error(`GET ${path} answered ${answer.status.toString()}`);
    }
    return answer.body;
  }

  private variables(): NodeJS.ProcessEnv {
    return {
      ...process.env,
      ASPNETCORE_ENVIRONMENT: 'Development',
      ASPNETCORE_URLS: this.url,
      ASPNETCORE_WEBROOT: WEB_ROOT,
      Database__Path: this.databasePath,
      // The shortest intervals allowed, so that a journey need not wait long for them.
      Monitoring__OfflineCheckSeconds: '5',
      Monitoring__ReconcileSeconds: '10',
      ...this.environment,
    };
  }
}
