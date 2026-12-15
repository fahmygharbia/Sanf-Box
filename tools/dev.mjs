#!/usr/bin/env node
// Runs the app for development, one mode at a time, and stops what it started when this process stops.
//
//   both  the API on 5210 and the dev server on 4200 together (the default)
//   api   the API alone on 5210
//   web   the dev server alone on 4200, against an API that is already running
//
// The two stay separate processes on separate ports, exactly as they run alone; this only saves a
// terminal and remembers the ports. It touches nothing else: no database, no migrations, no secrets.
import { spawn, spawnSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { createServer } from 'node:net';
import path from 'node:path';

const modes = {
  both: { api: true, web: true, says: 'API http://127.0.0.1:5210   screen http://localhost:4200' },
  api: { api: true, web: false, says: 'API http://127.0.0.1:5210   document at /swagger' },
  web: { api: false, web: true, says: 'screen http://localhost:4200   API expected on 5210' },
};

const windows = process.platform === 'win32';
const root = path.resolve(import.meta.dirname, '..');
const screen = path.join(root, 'frontend');
const running = [];
let stopping = false;

const usage = () => {
  console.error('Usage: dev [both|api|web]');
  console.error('  both  the API on 5210 and the dev server on 4200 together (the default)');
  console.error('  api   the API alone on 5210');
  console.error('  web   the dev server alone on 4200, against an API that is already running');
};

const isFree = (port) =>
  new Promise((resolve) => {
    const probe = createServer();
    probe.once('error', () => resolve(false));
    probe.once('listening', () => probe.close(() => resolve(true)));
    probe.listen(port, '127.0.0.1');
  });

const relay = (name, chunk) => {
  for (const line of String(chunk).split(/\r?\n/)) {
    if (line.trim() !== '') {
      console.log(`[${name}] ${line}`);
    }
  }
};

const stop = () => {
  if (stopping) {
    return;
  }

  stopping = true;
  for (const { child } of running) {
    if (child.exitCode !== null || child.signalCode !== null) {
      continue;
    }

    if (windows) {
      spawnSync('taskkill', ['/pid', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
    } else {
      try {
        // SIGINT, not SIGTERM: ng serve prints a stack trace on SIGTERM and nothing useful comes of it.
        process.kill(-child.pid, 'SIGINT');
      } catch {
        // Already gone.
      }
    }
  }
};

const start = (name, command, args, cwd) => {
  const child = spawn(command, args, {
    cwd,
    shell: windows,
    detached: !windows,
    stdio: ['ignore', 'pipe', 'pipe'],
    env: process.env,
  });

  child.stdout.on('data', (chunk) => relay(name, chunk));
  child.stderr.on('data', (chunk) => relay(name, chunk));
  child.on('exit', (code, signal) => {
    if (stopping) {
      return;
    }

    console.log(`[${name}] stopped (${signal ?? code}). Stopping the rest too.`);
    stop();
    process.exitCode = typeof code === 'number' ? code : 1;
  });

  running.push({ name, child });
};

const main = async () => {
  const mode = process.argv[2] ?? 'both';
  const plan = modes[mode];
  if (plan === undefined) {
    usage();
    process.exit(2);
  }

  if (plan.web && !existsSync(path.join(screen, 'node_modules'))) {
    console.error('The screen has no packages yet. Run this first, once:');
    console.error('  cd frontend && npm ci');
    process.exit(1);
  }

  const wanted = [];
  if (plan.api) {
    wanted.push([5210, 'the API']);
  }

  if (plan.web) {
    wanted.push([4200, 'the screen']);
  }

  for (const [port, what] of wanted) {
    if (!(await isFree(port))) {
      console.error(`Port ${port} is already in use, so ${what} cannot start there.`);
      console.error('Stop whatever is using it and run this again.');
      process.exit(1);
    }
  }

  if (mode === 'web' && (await isFree(5210))) {
    console.log('Nothing is answering on 5210, so the screen\'s /api calls will fail.');
    console.log('Start the API in another terminal with: dev api');
  }

  console.log(plan.says);
  console.log('Nothing else is set up for you: no database, no migrations, no secrets.');
  console.log('Ctrl+C stops what this started, and so does closing this window.');

  if (plan.api) {
    start('api', 'dotnet', ['run', '--project', path.join('src', 'SanfBox.Api')], root);
  }

  if (plan.web) {
    start('web', 'npm', ['start'], screen);
  }
};

process.on('SIGINT', () => {
  console.log('\nStopping.');
  stop();
  setTimeout(() => process.exit(0), 300);
});
process.on('SIGTERM', () => {
  stop();
  process.exit(0);
});
process.on('exit', stop);

await main();
