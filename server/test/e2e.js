const { spawn } = require('child_process');
const { io } = require('socket.io-client');
const assert = require('assert');
const path = require('path');
const SERVER_DIR = path.join(__dirname, '..');

const PORT = 3111;
const URL = `http://localhost:${PORT}`;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let passed = 0;
const ok = (name, cond, extra) => {
  if (!cond) { console.error('FAIL:', name, extra ?? ''); process.exitCode = 1; throw new Error('fail ' + name); }
  passed++; console.log('ok  -', name);
};

function connect() {
  return new Promise((resolve, reject) => {
    const s = io(URL, { transports: ['websocket'], reconnection: false });
    s.once('connect', () => resolve(s));
    s.once('connect_error', reject);
  });
}
const ack = (s, ev, data) => new Promise((res) => s.emit(ev, data, res));
const once = (s, ev, ms = 1500) => new Promise((res) => {
  const t = setTimeout(() => res(null), ms);
  s.once(ev, (d) => { clearTimeout(t); res(d); });
});

(async () => {
  const srv = spawn('node', ['-r', path.join(__dirname, 'stub-db.js'), 'index.js'], { cwd: SERVER_DIR, env: { ...process.env, PORT: String(PORT), SEED_LEGACY: '1' }, stdio: ['ignore', 'pipe', 'pipe'] });
  srv.stdout.on('data', (d) => process.stdout.write('[srv] ' + d));
  srv.stderr.on('data', (d) => process.stderr.write('[srv-err] ' + d));
  try {
    for (let i = 0; i < 50; i++) {
      try { const h = await (await fetch(URL + '/health')).json(); if (h.db === 'connected') break; } catch {}
      await sleep(200);
    }


    const a = await connect();
    let r = await ack(a, 'auth', { mode: 'register', username: 'Alpha1', password: 'x' });
    ok('short password rejected', !r.ok && r.code === 'invalid_password', r);
    r = await ack(a, 'auth', { mode: 'register', username: 'ab', password: 'secret1' });
    ok('bad username rejected', !r.ok && r.code === 'invalid_username', r);
    r = await ack(a, 'auth', { mode: 'register', username: 'Alpha1', password: 'secret1' });
    ok('register ok', r.ok && r.token && r.profile.money === 5000 && r.profile.position === null, r);
    const tokenA = r.token;

    const dup = await connect();
    r = await ack(dup, 'auth', { mode: 'register', username: 'alpha1', password: 'secret1' });
    ok('case-insensitive duplicate rejected', !r.ok && r.code === 'username_taken', r);
    r = await ack(dup, 'auth', { mode: 'login', username: 'Alpha1', password: 'wrongpw' });
    ok('wrong password rejected', !r.ok && r.code === 'invalid_credentials', r);
    r = await ack(dup, 'auth', { mode: 'token', username: 'Alpha1', token: 'nope' });
    ok('bad token rejected', !r.ok && r.code === 'invalid_token', r);
    dup.close();

    // legacy claim
    const l = await connect();
    r = await ack(l, 'auth', { mode: 'register', username: 'Legacy1', password: 'secret1' });
    ok('legacy account claimed with kept data', r.ok && r.profile.money === 1000, r);
    const l2 = await connect();
    r = await ack(l2, 'auth', { mode: 'register', username: 'Legacy1', password: 'other11' });
    ok('claimed account cannot be claimed again', !r.ok && r.code === 'username_taken', r);
    l.close(); l2.close();

    // chat: global + local + commands + rate limit
    const b = await connect();
    r = await ack(b, 'auth', { mode: 'register', username: 'Beta2', password: 'secret2' });
    ok('second player registered', r.ok, r);
    a.emit('player_move', { position: { x: 0, y: 1, z: 0 }, yaw: 1 });
    b.emit('player_move', { position: { x: 500, y: 1, z: 500 }, yaw: 0 });
    await sleep(150);

    let p = once(b, 'chat_message');
    a.emit('chat', { channel: 'global', text: '  Привет   всем  ' });
    let m = await p;
    ok('global chat delivered + normalized', m && m.channel === 'global' && m.from === 'Alpha1' && m.text === 'Привет всем', m);

    p = once(b, 'chat_message', 500);
    a.emit('chat', { channel: 'local', text: 'слышно?' });
    m = await p;
    ok('local chat NOT delivered to far player', m === null, m);

    b.emit('player_move', { position: { x: 10, y: 1, z: 10 }, yaw: 0 });
    await sleep(150);
    p = once(b, 'chat_message');
    a.emit('chat', { channel: 'global', text: '/me кивает' });
    m = await p;
    ok('/me is a local-channel message to nearby player', m && m.channel === 'me' && m.text === 'кивает', m);

    p = once(a, 'error_message');
    a.emit('chat', { text: '/hack something' });
    m = await p;
    ok('unknown command rejected', m && m.code === 'chat_command', m);

    let limited = null;
    a.on('error_message', (e) => { if (e.code === 'chat_rate') limited = e; });
    for (let i = 0; i < 8; i++) a.emit('chat', { channel: 'global', text: 'spam ' + i });
    await sleep(300);
    ok('chat rate limit kicks in', limited !== null);

    // persistence
    a.emit('player_move', { position: { x: 42, y: 1.5, z: -17 }, yaw: 0 });
    a.emit('save_state', { money: 7777, health: 80, armor: 10, weapons: { pistol: 9, uzi: 0 }, currentWeapon: 'pistol', position: { x: 42, y: 1.5, z: -17 } });
    await sleep(200);
    a.emit('save_state', { money: -5, health: 80, armor: 10, weapons: { pistol: 9, uzi: 0 }, currentWeapon: 'pistol', position: { x: 1, y: 1, z: 1 } });
    a.emit('save_state', { money: 9e12, health: 80, armor: 10, weapons: { pistol: 9, uzi: 0 }, currentWeapon: 'pistol', position: { x: 1, y: 1, z: 1 } });
    await sleep(200);

    // second device logs in -> first is kicked, progress preserved
    const kicked = once(a, 'kicked', 3000);
    const a2 = await connect();
    r = await ack(a2, 'auth', { mode: 'token', username: 'Alpha1', token: tokenA });
    ok('token login ok', r.ok, r);
    ok('invalid saves ignored, valid save persisted', r.profile.money === 7777 && r.profile.health === 80 && r.profile.armor === 10 && r.profile.weapons.pistol === 9 && r.profile.currentWeapon === 'pistol', r.profile);
    ok('position persisted', r.profile.position && r.profile.position.x === 42 && r.profile.position.z === -17, r.profile.position);
    ok('old session kicked', (await kicked) !== null);

    const a3 = await connect();
    r = await ack(a3, 'auth', { mode: 'login', username: 'ALPHA1', password: 'secret1' });
    ok('login is case-insensitive and ok', r.ok && r.token && r.token !== tokenA, r);
    ok('new accounts start as civilians', r.profile.faction === 'civilian', r.profile);
    const tokenA3 = r.token;
    r = await ack(a3, 'auth', { mode: 'token', username: 'Alpha1', token: r.token });
    ok('re-auth on an authed socket is refused', !r.ok, r);

    // factions: default, validation, cooldown, broadcast, persistence
    r = await ack(a3, 'set_faction', { faction: 'wizard' });
    ok('unknown faction rejected', !r.ok && r.code === 'invalid_faction', r);
    p = once(b, 'player_faction');
    r = await ack(a3, 'set_faction', { faction: 'police' });
    ok('joining the police works', r.ok && r.faction === 'police', r);
    m = await p;
    ok('faction change broadcast to others', m && m.faction === 'police' && typeof m.id === 'string', m);
    r = await ack(a3, 'set_faction', { faction: 'gang' });
    ok('switching again is rate limited', !r.ok && r.code === 'faction_cooldown', r);

    // arrests
    a3.emit('player_move', { position: { x: 12, y: 1, z: 10 }, yaw: 0, wanted: 0 });
    b.emit('player_move', { position: { x: 10, y: 1, z: 10 }, yaw: 0, wanted: 0 });
    await sleep(150);
    const bId = b.id;
    p = once(a3, 'error_message');
    a3.emit('arrest', { targetId: bId });
    m = await p;
    ok('cannot arrest someone who is not wanted', m && m.code === 'arrest_not_wanted', m);

    b.emit('player_move', { position: { x: 10, y: 1, z: 10 }, yaw: 0, wanted: 3 });
    a3.emit('player_move', { position: { x: 80, y: 1, z: 80 }, yaw: 0 });
    await sleep(150);
    p = once(a3, 'error_message');
    a3.emit('arrest', { targetId: bId });
    m = await p;
    ok('cannot arrest from far away', m && m.code === 'arrest_far', m);

    let sawMove = null;
    a3.once('player_moved', (e) => { sawMove = e; });
    b.emit('player_move', { position: { x: 10, y: 1, z: 10 }, yaw: 0, wanted: 3 });
    await sleep(150);
    ok('wanted level and faction are in the public player entry', sawMove && sawMove.wanted === 3 && sawMove.faction === 'civilian', sawMove);

    p = once(b, 'arrest_ok', 500);
    b.emit('arrest', { targetId: a3.id });
    ok('non-police cannot arrest', (await p) === null);

    a3.emit('player_move', { position: { x: 11, y: 1, z: 10 }, yaw: 0 });
    await sleep(150);
    const arrested = once(b, 'arrested');
    const done = once(a3, 'arrest_ok');
    const announce = once(b, 'chat_message');
    a3.emit('arrest', { targetId: bId });
    const [ar, dn, an] = await Promise.all([arrested, done, announce]);
    ok('arrest: target is fined per star', ar && ar.fine === 900 && ar.by === 'Alpha1', ar);
    ok('arrest: police get a reward', dn && dn.reward === 900 && dn.target === 'Beta2', dn);
    ok('arrest is announced in global chat', an && an.from === 'Полиция' && /Alpha1/.test(an.text), an);

    b.emit('player_move', { position: { x: 10, y: 1, z: 10 }, yaw: 0, wanted: 4 });
    await sleep(5000);
    p = once(b, 'arrested', 400);
    a3.emit('arrest', { targetId: bId });
    ok('a just-arrested player is protected from re-arrest', (await p) === null);

    const police = await connect();
    r = await ack(police, 'auth', { mode: 'token', username: 'Alpha1', token: tokenA3 });
    ok('faction persisted across sessions', r.ok && r.profile.faction === 'police', r.profile);
    police.close();

    // appearance: validation, broadcast, persistence
    r = await ack(b, 'set_skin', { skin: 'j' });
    ok('role-only skin rejected', !r.ok && r.code === 'invalid_skin', r);
    r = await ack(b, 'set_skin', { skin: 42 });
    ok('non-string skin rejected', !r.ok && r.code === 'invalid_skin', r);
    const watcher = await connect();
    r = await ack(watcher, 'auth', { mode: 'register', username: 'Gamma3', password: 'secret3' });
    p = once(watcher, 'player_skin');
    r = await ack(b, 'set_skin', { skin: 'k' });
    ok('valid skin accepted', r.ok && r.skin === 'k', r);
    m = await p;
    ok('skin change broadcast to others', m && m.skin === 'k' && typeof m.id === 'string', m);
    const bAgain = await connect();
    r = await ack(bAgain, 'auth', { mode: 'login', username: 'Beta2', password: 'secret2' });
    ok('skin persisted across sessions', r.ok && r.profile.skin === 'k', r.profile);

    // job stats + leaderboards
    watcher.emit('job_done', { type: 'hack', reward: 100 });
    watcher.emit('job_done', { type: 'taxi', reward: 999999 });
    watcher.emit('job_done', { type: 'taxi', reward: 800 });
    watcher.emit('job_done', { type: 'taxi', reward: 800 }); // too soon after the previous one
    await sleep(200);
    r = await ack(watcher, 'leaderboard', {});
    const jobRow = r.ok && r.board.jobs.find((x) => x.username === 'Gamma3');
    ok('job stats: bad reports ignored, rate limited, valid one counted', jobRow && jobRow.value === 1, r.board && r.board.jobs);
    ok('leaderboard lists richest players', r.ok && r.board.money.length > 0 && r.board.money[0].value >= r.board.money[r.board.money.length - 1].value, r.board && r.board.money);
    ok('arrests ranking shows the police', r.board.arrests.some((x) => x.username === 'Alpha1' && x.value >= 1), r.board.arrests);

    // gangs
    const chatOf = (sock, pred, ms = 800) => new Promise((resolve) => {
      const t = setTimeout(() => { sock.off('chat_message', h); resolve(null); }, ms);
      const h = (m) => { if (pred(m)) { clearTimeout(t); sock.off('chat_message', h); resolve(m); } };
      sock.on('chat_message', h);
    });
    let gp = chatOf(watcher, (m) => m.from === 'Банда' && /создана/.test(m.text));
    const gs = once(watcher, 'gang_state');
    watcher.emit('chat', { text: '/gang create Wolves', channel: 'global' });
    ok('gang created', (await gp) !== null);
    m = await gs;
    ok('creator gets gang_state', m && m.gang === 'Wolves', m);
    gp = chatOf(bAgain, (m2) => m2.from === 'Банда' && /не в банде/.test(m2.text));
    bAgain.emit('chat', { text: '/gc hello', channel: 'global' });
    ok('gang chat refused outside a gang', (await gp) !== null);
    await sleep(5200);
    gp = chatOf(bAgain, (m2) => m2.from === 'Банда' && /уже есть/.test(m2.text));
    bAgain.emit('chat', { text: '/gang create wolves', channel: 'global' });
    ok('gang names are unique (case-insensitive)', (await gp) !== null);
    await sleep(5200);
    gp = chatOf(bAgain, (m2) => m2.from === 'Банда' && /вступили/.test(m2.text));
    bAgain.emit('chat', { text: '/gang join WOLVES', channel: 'global' });
    ok('joining a gang by name works', (await gp) !== null);
    const mate = chatOf(watcher, (m2) => m2.channel === 'gang' && m2.from === 'Beta2' && m2.text === 'hi pack');
    bAgain.emit('chat', { text: '/gc hi pack', channel: 'global' });
    ok('gang chat reaches gang mates', (await mate) !== null);
    const outsider = await connect();
    r = await ack(outsider, 'auth', { mode: 'register', username: 'Delta4', password: 'secret4' });
    const leak = chatOf(outsider, (m2) => m2.channel === 'gang', 600);
    await sleep(100);
    bAgain.emit('chat', { text: '/gc secret', channel: 'global' });
    ok('gang chat does not leak to outsiders', (await leak) === null);
    outsider.close();
    bAgain.close();
    watcher.close();

    // login brute force limiter (same IP)
    let blocked = false;
    for (let i = 0; i < 14; i++) {
      const s = await connect();
      const res = await ack(s, 'auth', { mode: 'login', username: 'Beta2', password: 'bad' + i });
      if (res.code === 'rate_limited') blocked = true;
      s.close();
    }
    ok('brute-force limiter blocks after repeated failures', blocked);

    console.log(`\nALL ${passed} CHECKS PASSED`);
  } catch (e) {
    console.error('E2E error:', e.message);
    process.exitCode = 1;
  } finally {
    srv.kill();
    process.exit(process.exitCode || 0);
  }
})();
