import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';

const updates = new EventTarget();
const changed = () => updates.dispatchEvent(new Event('change'));
let connected = () => false;
export function startUpdates() {
  const hub = new HubConnectionBuilder()
    .withUrl('/live')
    .configureLogging(LogLevel.Warning)
    .withAutomaticReconnect()
    .build();
  hub.on('YardChanged', changed);
  hub.onreconnected(changed);

  connected = () => hub.state === HubConnectionState.Connected;
  let stopped = false;
  let retry: number | undefined;
  function reconnect() {
    if (!stopped) retry = window.setTimeout(connect, 30000);
  }
  function connect() {
    hub
      .start()
      .then(() => {
        if (retry !== undefined) changed();
      })
      .catch(reconnect);
  }
  hub.onclose(reconnect);
  connect();
  return () => {
    stopped = true;
    clearTimeout(retry);
    void hub.stop();
  };
}

export function watchUpdates(refresh: () => void, started: () => number = () => 0) {
  let pending: number | undefined;
  let last = Date.now();
  let changedAt = 0;

  function update() {
    if (document.hidden || document.querySelector('dialog[open]')) return;
    last = Date.now();
    refresh();
  }
  function afterDialog() {
    if (changedAt > started()) schedule();
  }
  function schedule() {
    changedAt = Date.now();
    if (pending !== undefined) return;
    pending = window.setTimeout(() => {
      pending = undefined;
      if (changedAt > started()) update();
    }, 350);
  }
  function storage(event: StorageEvent) {
    if (!connected() && event.key === 'yard-update') schedule();
  }
  const timer = window.setInterval(() => {
    if (!connected() || Date.now() - last >= 120000) update();
  }, 30000);
  updates.addEventListener('change', schedule);
  window.addEventListener('storage', storage);
  document.addEventListener('visibilitychange', update);
  document.addEventListener('close', afterDialog, true);
  return () => {
    clearTimeout(pending);
    clearInterval(timer);
    updates.removeEventListener('change', schedule);
    window.removeEventListener('storage', storage);
    document.removeEventListener('visibilitychange', update);
    document.removeEventListener('close', afterDialog, true);
  };
}
