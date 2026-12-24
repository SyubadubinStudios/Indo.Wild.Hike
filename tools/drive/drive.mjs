// Drives the real desktop app over the DevTools protocol: runs steps, saves screenshots, prints page errors.
//   node tools/drive/drive.mjs <output folder> <step> ...
// Steps: size:<width>x<height>  shot:<name>  photo:<name> (the in-game camera, without interface)  js:<expression>  key:<code>[:ms]  click:<visible text>  wait:<ms>  until:<expression>
// Start the app first with WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9222 and IWH_DATA set to a throwaway folder.
import { mkdir, writeFile } from 'node:fs/promises';

const [folder, ...steps] = process.argv.slice(2);
const port = process.env.PORT ?? 9222;
await mkdir(folder, { recursive: true });

async function connect() {
  for (let i = 0; i < 100; i++) {
    try {
      const page = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find((t) => t.type === 'page');
      if (page) return new WebSocket(page.webSocketDebuggerUrl);
    } catch { /* not listening yet */ }
    await new Promise((r) => setTimeout(r, 200));
  }
  throw new Error('The app is not listening for DevTools.');
}

const socket = await connect(), waiting = new Map();
let next = 0;
await new Promise((resolve) => { socket.onopen = resolve; });
socket.onmessage = ({ data }) => {
  const message = JSON.parse(data);
  if (message.id) waiting.get(message.id)?.(message);
  else if (message.method === 'Runtime.exceptionThrown') console.log('EXCEPTION', message.params.exceptionDetails.exception?.description ?? message.params.exceptionDetails.text);
  else if (message.method === 'Runtime.consoleAPICalled' && ['error', 'warning'].includes(message.params.type)) console.log(message.params.type.toUpperCase(), message.params.args.map((a) => a.value ?? a.description).join(' ').slice(0, 500));
};
const send = (method, params = {}) => new Promise((resolve) => { waiting.set(++next, resolve); socket.send(JSON.stringify({ id: next, method, params })); });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const run = async (expression) => {
  const { result } = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true, userGesture: true });
  if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
  return result.result.value;
};
const KEYS = { Escape: ['Escape', 27], Tab: ['Tab', 9], Space: [' ', 32], Enter: ['Enter', 13], ShiftLeft: ['Shift', 16] };
const key = async (code, ms = 60) => {
  const [name, vk] = KEYS[code] ?? [code.replace(/Key|Digit/, '').toLowerCase(), code.at(-1).charCodeAt(0)];
  await send('Input.dispatchKeyEvent', { type: 'keyDown', code, key: name, windowsVirtualKeyCode: vk });
  await sleep(ms);
  await send('Input.dispatchKeyEvent', { type: 'keyUp', code, key: name, windowsVirtualKeyCode: vk });
};

await send('Runtime.enable');
for (const step of steps) {
  const at = step.indexOf(':'), kind = step.slice(0, at), value = step.slice(at + 1);
  if (kind === 'wait') await sleep(Number(value));
  else if (kind === 'js') { const result = await run(value); if (result !== undefined) console.log(typeof result === 'string' ? result : JSON.stringify(result)); }
  else if (kind === 'key') { const [code, ms] = value.split(':'); await key(code, Number(ms ?? 60)); }
  else if (kind === 'click') {
    const hit = await run(`(() => { const b = [...document.querySelectorAll('button')].find((b) => b.innerText.includes(${JSON.stringify(value)})); b?.click(); return !!b; })()`);
    if (!hit) throw new Error(`No button "${value}". Visible: ${await run("document.querySelector(\".ui\").innerText.slice(0, 300)")}`);
  } else if (kind === 'until') {
    const end = Date.now() + 25000;
    while (!(await run(value))) { if (Date.now() > end) throw new Error(`Timed out: ${value}`); await sleep(150); }
  } else if (kind === 'size') {
    const [width, height] = value.split('x').map(Number);
    await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
  } else if (kind === 'photo') {
    const base64 = await run('iwh.shoot().then((s) => btoa(Array.from(s.image, (b) => String.fromCharCode(b)).join("")))');
    await writeFile(`${folder}/${value}.jpg`, Buffer.from(base64, 'base64'));
  } else if (kind === 'shot') {
    const { result } = await send('Page.captureScreenshot', { format: 'jpeg', quality: 88 });
    await writeFile(`${folder}/${value}.jpg`, Buffer.from(result.data, 'base64'));
  } else throw new Error(`Unknown step ${step}`);
}
socket.close();
