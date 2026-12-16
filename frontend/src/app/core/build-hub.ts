import { Injectable } from '@angular/core';
import { HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import { BuildProgress } from './models';

/** Where the build's own channel lives: beside /api, not inside it. */
const HUB_URL = '/hubs/build';

/**
 * The build's own channel. The server pushes each stage as it happens, so the screen stops asking every two
 * seconds. The poll stays behind it as the fallback: if this cannot open, or opens and drops, the caller
 * goes back to asking and the build does not notice either way.
 */
@Injectable({ providedIn: 'root' })
export class BuildHub {
  private connection: HubConnection | null = null;

  /**
   * Follows one build. `onProgress` gets every push for this build, `onDrop` fires when the channel closes
   * so the caller can fall back to the poll. Answers whether the channel is up.
   */
  async follow(
    buildId: string,
    onProgress: (running: BuildProgress) => void,
    onDrop: () => void,
  ): Promise<boolean> {
    await this.stop();

    const connection = new HubConnectionBuilder()
      .withUrl(HUB_URL)
      .withAutomaticReconnect()
      .configureLogging(LogLevel.None)
      .build();

    connection.on('progress', (id: string, running: BuildProgress) => {
      // A push for another build is not this screen's news.
      if (id === buildId) {
        onProgress(running);
      }
    });

    connection.onreconnecting(() => onDrop());
    connection.onclose(() => onDrop());

    this.connection = connection;
    try {
      await connection.start();
      await connection.invoke('Subscribe', buildId);
      return true;
    } catch {
      // No channel. The caller keeps asking; nothing about the build changes because of this.
      await this.stop();
      return false;
    }
  }

  /** Closes the channel. Called when the screen stops watching, so nothing is left open behind it. */
  async stop(): Promise<void> {
    const connection = this.connection;
    this.connection = null;
    if (!connection) {
      return;
    }

    try {
      await connection.stop();
    } catch {
      // Closing a socket that is already gone is not an error.
    }
  }
}
