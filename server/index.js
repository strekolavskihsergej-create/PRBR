const path = require('path');
require('dotenv').config({ path: path.join(__dirname, '.env') });

const express = require('express');
const http = require('http');
const { Server } = require('socket.io');
const mongoose = require('mongoose');
const Player = require('./models/Player');
const { hashPassword, verifyPassword, newToken, hashToken, verifyToken } = require('./lib/auth');
const { createLimiter } = require('./lib/limiter');

const PORT = Number(process.env.PORT) || 3000;
const WORLD_ROOM = 'world';
const USERNAME_RE = /^[\wа-яА-ЯёЁ]{3,20}$/u;
const PASSWORD_MIN = 6;
const PASSWORD_MAX = 64;
const SAVE_MIN_INTERVAL_MS = 5000;
const WORLD_LIMIT = 1000;
const LOCAL_CHAT_RADIUS = 100;
const CHAT_MAX_LEN = 200;
const WEAPONS = ['fist', 'pistol', 'uzi'];
const FACTIONS = ['civilian', 'police', 'gang', 'taxi'];
// Civilian look letters (Kenney character-<letter>.glb); must match CIVILIAN_LETTERS in web/src/factions.ts.
const SKINS = ['a', 'b', 'c', 'e', 'f', 'i', 'k', 'm', 'p'];
const JOB_TYPES = ['taxi', 'courier', 'robbery', 'trucker', 'mechanic', 'race'];
const JOB_MIN_INTERVAL_MS = 8000; // no real job finishes faster than this
const JOB_REWARD_MAX = 6000;
const GANG_RE = /^[\wа-яА-ЯёЁ]{3,16}$/u;
const GANG_MAX_MEMBERS = 30;
const GANG_ACTION_COOLDOWN_MS = 5000;
const BOARD_TTL_MS = 30 * 1000;
const BOARD_SIZE = 10;
const FACTION_SWITCH_COOLDOWN_MS = 30 * 1000;
const ARREST_RANGE = 5; // a bit above the 3 m the client asks for, to absorb network lag
const ARREST_COOLDOWN_MS = 4000;
const ARRESTED_PROTECTION_MS = 60 * 1000;
const ARREST_REWARD_PER_STAR = 300;

let dbConnected = false;
// socket.id -> { id, username, playerId, position, yaw, faction, wanted, moved, state, lastSave, ... }
const online = new Map();

const loginFailures = createLimiter({ max: 10, windowMs: 10 * 60 * 1000 });
const registrations = createLimiter({ max: 5, windowMs: 60 * 60 * 1000 });
const chatLimiter = createLimiter({ max: 5, windowMs: 8000 });

const app = express();

// The 3D client (web/ build, copied to public/game). Served from this origin so the
// Android WebView loads it over https and can talk to the same host.
const GAME_DIR = path.join(__dirname, 'public', 'game');
app.use('/assets', express.static(path.join(GAME_DIR, 'assets'), { maxAge: '1y', immutable: true }));
app.use(
  express.static(GAME_DIR, {
    index: 'index.html',
    maxAge: 0,
    // Phones must pick up a new build on the next launch instead of a cached index.html.
    setHeaders: (res, filePath) => {
      if (filePath.endsWith('.html')) res.setHeader('Cache-Control', 'no-store');
    },
  }),
);

const server = http.createServer(app);
const io = new Server(server, {
  cors: { origin: '*', methods: ['GET', 'POST'] },
  maxHttpBufferSize: 1e5
});

app.get('/api/status', (req, res) => {
  res.json({ name: 'Black Russia Server', status: 'ok', online: online.size });
});

app.get('/health', (req, res) => {
  res.json({
    status: 'ok',
    db: dbConnected ? 'connected' : 'disconnected',
    online: online.size,
    uptime: Math.round(process.uptime())
  });
});

mongoose.connect(process.env.MONGO_URI || 'mongodb://localhost:27017/zaharrp', {
  serverSelectionTimeoutMS: 5000
})
  .then(() => {
    dbConnected = true;
    console.log('Подключено к MongoDB');
  })
  .catch(err => console.error('Ошибка БД:', err));

// ── helpers ──────────────────────────────────────────────────────────────────

const fail = (code, message) => ({ ok: false, code, message });

function clientIp(socket) {
  const fwd = socket.handshake.headers['x-forwarded-for'];
  if (typeof fwd === 'string' && fwd) return fwd.split(',')[0].trim();
  return socket.handshake.address || 'unknown';
}

function isCoord(v, limit) {
  return Number.isFinite(v) && Math.abs(v) <= limit;
}

function cleanSkin(v) {
  return typeof v === 'string' && SKINS.includes(v) ? v : '';
}

function publicEntry(e) {
  return { id: e.id, username: e.username, position: e.position, yaw: e.yaw, faction: e.faction, wanted: e.wanted, skin: e.skin, gang: e.gang };
}

function profileOf(doc) {
  return {
    username: doc.username,
    money: doc.money,
    health: doc.health,
    armor: doc.armor,
    position: doc.hasPosition ? { x: doc.position.x, y: doc.position.y, z: doc.position.z } : null,
    weapons: { pistol: doc.weapons.pistol, uzi: doc.weapons.uzi },
    currentWeapon: doc.currentWeapon,
    faction: FACTIONS.includes(doc.faction) ? doc.faction : 'civilian',
    skin: cleanSkin(doc.skin),
    gang: typeof doc.gang === 'string' ? doc.gang : '',
    stats: { jobsDone: doc.jobsDone || 0, arrests: doc.arrests || 0 }
  };
}

async function findAccount(name) {
  const lower = name.toLowerCase();
  return (await Player.findOne({ usernameLower: lower })) || (await Player.findOne({ username: name }));
}

// State reported by the client. Bounds are sanity checks only — the economy is still
// client-authoritative, so this does not stop a determined cheater.
function sanitizeState(data) {
  if (!data || typeof data !== 'object') return null;
  const money = Math.floor(Number(data.money));
  const health = Number(data.health);
  const armor = Number(data.armor);
  const w = data.weapons || {};
  const pistol = Math.floor(Number(w.pistol));
  const uzi = Math.floor(Number(w.uzi));
  const p = data.position;

  if (!Number.isFinite(money) || money < 0 || money > 1e9) return null;
  if (!Number.isFinite(health) || !Number.isFinite(armor)) return null;
  if (!Number.isFinite(pistol) || !Number.isFinite(uzi) || pistol < 0 || uzi < 0) return null;
  if (!WEAPONS.includes(data.currentWeapon)) return null;
  if (!p || !isCoord(p.x, WORLD_LIMIT) || !isCoord(p.y, 200) || !isCoord(p.z, WORLD_LIMIT)) return null;

  return {
    money,
    health: Math.min(100, Math.max(1, health)),
    armor: Math.min(100, Math.max(0, armor)),
    pistol: Math.min(500, pistol),
    uzi: Math.min(500, uzi),
    currentWeapon: data.currentWeapon,
    position: { x: p.x, y: p.y, z: p.z }
  };
}

async function persistEntry(entry) {
  if (!dbConnected || !entry || !entry.playerId) return;
  const set = {};
  if (entry.state) {
    set.money = entry.state.money;
    set.health = entry.state.health;
    set.armor = entry.state.armor;
    set['weapons.pistol'] = entry.state.pistol;
    set['weapons.uzi'] = entry.state.uzi;
    set.currentWeapon = entry.state.currentWeapon;
  }
  if (entry.moved) {
    set.position = entry.position;
    set.hasPosition = true;
  }
  if (!Object.keys(set).length) return;
  try {
    await Player.updateOne({ _id: entry.playerId }, { $set: set });
  } catch (err) {
    console.error('Ошибка сохранения игрока:', entry.username, err);
  }
}

async function kickExistingSession(playerId) {
  for (const [sid, entry] of online) {
    if (entry.playerId !== playerId) continue;
    const old = io.sockets.sockets.get(sid);
    await persistEntry(entry);
    if (old) {
      old.emit('kicked', { message: 'Вы вошли в аккаунт с другого устройства' });
      old.disconnect(true);
    }
  }
}

function parseChat(rawText, rawChannel) {
  let text = typeof rawText === 'string' ? rawText : '';
  // eslint-disable-next-line no-control-regex
  text = text.replace(/[\u0000-\u001f\u007f]/g, ' ').replace(/\s+/g, ' ').trim();
  let channel = rawChannel === 'local' ? 'local' : 'global';

  const cmd = /^\/(me|do|l|g|gc)(?:\s+(.*))?$/iu.exec(text);
  if (cmd) {
    const name = cmd[1].toLowerCase();
    text = (cmd[2] || '').trim();
    channel = name === 'l' ? 'local' : name === 'g' ? 'global' : name === 'gc' ? 'gang' : name;
  } else if (text.startsWith('/')) {
    return { error: 'Неизвестная команда. Доступно: /me /do /l /g /gc /gang' };
  }

  if (!text) return { ignore: true };
  if (text.length > CHAT_MAX_LEN) text = text.slice(0, CHAT_MAX_LEN);
  return { channel, text };
}


// ── gangs & leaderboards ─────────────────────────────────────────────────────

function sysMessage(socket, text) {
  socket.emit('chat_message', { channel: 'gang', from: 'Банда', text });
}

async function setGang(socket, entry, name) {
  entry.gang = name;
  if (dbConnected) {
    try {
      await Player.updateOne({ _id: entry.playerId }, { $set: { gang: name, gangLower: name.toLowerCase() } });
    } catch (err) {
      console.error('Ошибка сохранения банды:', entry.username, err);
    }
  }
  boardCache.at = 0;
  socket.emit('gang_state', { gang: name });
  socket.to(WORLD_ROOM).emit('player_gang', { id: socket.id, gang: name });
}

async function handleGangCommand(socket, entry, sub, arg) {
  const now = Date.now();
  if (sub && sub !== 'info' && now - entry.lastGangAction < GANG_ACTION_COOLDOWN_MS) {
    return sysMessage(socket, 'Подождите несколько секунд');
  }
  if (sub === 'create' || sub === 'join') {
    if (entry.gang) return sysMessage(socket, `Вы уже в банде «${entry.gang}». Сначала /gang leave`);
    if (!GANG_RE.test(arg)) return sysMessage(socket, 'Название банды: 3-16 символов, буквы, цифры и _');
    entry.lastGangAction = now;
    const lower = arg.toLowerCase();
    if (!dbConnected) return sysMessage(socket, 'База данных недоступна');
    const members = await Player.countDocuments({ gangLower: lower });
    if (sub === 'create') {
      if (members > 0) return sysMessage(socket, 'Банда с таким названием уже есть');
      await setGang(socket, entry, arg);
      return sysMessage(socket, `Банда «${arg}» создана. Пригласите друзей: /gang join ${arg}. Чат банды: /gc текст`);
    }
    if (members === 0) return sysMessage(socket, 'Такой банды нет. Создать: /gang create Название');
    if (members >= GANG_MAX_MEMBERS) return sysMessage(socket, 'В банде нет мест');
    const doc = await Player.findOne({ gangLower: lower });
    const name = doc && doc.gang ? doc.gang : arg;
    await setGang(socket, entry, name);
    return sysMessage(socket, `Вы вступили в банду «${name}». Чат банды: /gc текст`);
  }
  if (sub === 'leave') {
    if (!entry.gang) return sysMessage(socket, 'Вы не состоите в банде');
    entry.lastGangAction = now;
    const old = entry.gang;
    await setGang(socket, entry, '');
    return sysMessage(socket, `Вы покинули банду «${old}»`);
  }
  if (!entry.gang) {
    return sysMessage(socket, 'Вы не в банде. /gang create Название — создать, /gang join Название — вступить');
  }
  const mates = [];
  for (const other of online.values()) if (other.gang === entry.gang) mates.push(other.username);
  sysMessage(socket, `Банда «${entry.gang}». Онлайн (${mates.length}): ${mates.join(', ')}. Чат: /gc текст, выйти: /gang leave`);
}

const boardCache = { at: 0, data: null };

async function topBy(field) {
  const docs = await Player.find({ [field]: { $gt: 0 } }).sort({ [field]: -1 }).limit(BOARD_SIZE).select('username ' + field);
  return docs.map((d) => ({ username: d.username, value: d[field] }));
}

async function buildBoard() {
  if (boardCache.data && Date.now() - boardCache.at < BOARD_TTL_MS) return boardCache.data;
  const data = dbConnected
    ? { money: await topBy('money'), jobs: await topBy('jobsDone'), arrests: await topBy('arrests') }
    : { money: [], jobs: [], arrests: [] };
  boardCache.at = Date.now();
  boardCache.data = data;
  return data;
}

// ── sockets ──────────────────────────────────────────────────────────────────

io.on('connection', (socket) => {
  console.log('Подключение:', socket.id);
  let authBusy = false;

  socket.on('auth', async (payload, ack) => {
    const reply = typeof ack === 'function' ? ack : () => {};
    if (authBusy || online.has(socket.id)) return reply(fail('busy', 'Повторите попытку'));
    authBusy = true;
    try {
      if (!dbConnected) return reply(fail('database_unavailable', 'База данных недоступна'));
      if (!payload || typeof payload !== 'object') return reply(fail('invalid_request', 'Некорректный запрос'));

      const mode = payload.mode;
      const name = typeof payload.username === 'string' ? payload.username.trim() : '';
      if (!['login', 'register', 'token'].includes(mode)) return reply(fail('invalid_request', 'Некорректный запрос'));
      if (!USERNAME_RE.test(name)) {
        return reply(fail('invalid_username', 'Ник: 3-20 символов, буквы, цифры и подчёркивание'));
      }

      const ip = clientIp(socket);
      if (loginFailures.isBlocked(ip)) {
        return reply(fail('rate_limited', 'Слишком много неудачных попыток, подождите несколько минут'));
      }

      let doc = null;
      let token = null;

      if (mode === 'register') {
        const password = payload.password;
        if (typeof password !== 'string' || password.length < PASSWORD_MIN || password.length > PASSWORD_MAX) {
          return reply(fail('invalid_password', `Пароль: от ${PASSWORD_MIN} до ${PASSWORD_MAX} символов`));
        }
        if (registrations.isBlocked(ip)) {
          return reply(fail('rate_limited', 'Слишком много регистраций с вашего адреса'));
        }

        const existing = await findAccount(name);
        // Legacy accounts created before passwords existed have no hash and can be claimed once.
        if (existing && existing.passwordHash) return reply(fail('username_taken', 'Этот ник уже занят'));

        const { hash, salt } = await hashPassword(password);
        token = newToken();
        const fields = {
          passwordHash: hash,
          passwordSalt: salt,
          tokenHash: hashToken(token),
          usernameLower: name.toLowerCase(),
          lastLogin: new Date()
        };
        try {
          if (existing) {
            doc = await Player.findOneAndUpdate(
              { _id: existing._id, passwordHash: null },
              { $set: fields },
              { new: true }
            );
            if (!doc) return reply(fail('username_taken', 'Этот ник уже занят'));
          } else {
            doc = await Player.create({ username: name, ...fields });
          }
        } catch (err) {
          if (err && err.code === 11000) return reply(fail('username_taken', 'Этот ник уже занят'));
          throw err;
        }
        registrations.record(ip);
      } else if (mode === 'login') {
        const password = payload.password;
        const found = typeof password === 'string' && password.length <= PASSWORD_MAX ? await findAccount(name) : null;
        const ok = found && (await verifyPassword(password, found.passwordHash, found.passwordSalt));
        if (!ok) {
          loginFailures.record(ip);
          return reply(fail('invalid_credentials', 'Неверный ник или пароль'));
        }
        token = newToken();
        found.tokenHash = hashToken(token);
        found.lastLogin = new Date();
        doc = await found.save();
      } else {
        const found = await findAccount(name);
        if (!found || !verifyToken(payload.token, found.tokenHash)) {
          loginFailures.record(ip);
          return reply(fail('invalid_token', 'Сессия истекла, войдите заново'));
        }
        found.lastLogin = new Date();
        doc = await found.save();
      }

      const playerId = doc._id.toString();
      await kickExistingSession(playerId);
      // Re-read: the kicked session may just have flushed newer progress.
      doc = (await Player.findById(playerId)) || doc;

      const entry = {
        id: socket.id,
        username: doc.username,
        playerId,
        position: doc.hasPosition ? { x: doc.position.x, y: doc.position.y, z: doc.position.z } : { x: 0, y: 0, z: 0 },
        yaw: 0,
        faction: FACTIONS.includes(doc.faction) ? doc.faction : 'civilian',
        skin: cleanSkin(doc.skin),
        gang: typeof doc.gang === 'string' ? doc.gang : '',
        lastJob: 0,
        lastGangAction: 0,
        wanted: 0,
        lastFactionSwitch: 0,
        lastArrest: 0,
        arrestedAt: 0,
        moved: false,
        state: null,
        lastSave: 0
      };

      socket.emit('players_list', Array.from(online.values()).map(publicEntry));
      online.set(socket.id, entry);
      socket.join(WORLD_ROOM);
      socket.to(WORLD_ROOM).emit('player_joined', publicEntry(entry));

      console.log('Игрок вошёл в мир:', doc.username);
      reply({ ok: true, token, profile: profileOf(doc) });
    } catch (err) {
      console.error('Ошибка auth:', err);
      reply(fail('server_error', 'Ошибка сервера, попробуйте ещё раз'));
    } finally {
      authBusy = false;
    }
  });

  socket.on('player_move', (data) => {
    const entry = online.get(socket.id);
    if (!entry) return;

    const position = data && data.position;
    if (!position || !isCoord(position.x, WORLD_LIMIT) || !isCoord(position.y, 200) || !isCoord(position.z, WORLD_LIMIT)) {
      return;
    }

    entry.position = { x: position.x, y: position.y, z: position.z };
    entry.yaw = Number.isFinite(data.yaw) ? data.yaw : entry.yaw;
    if (Number.isInteger(data.wanted) && data.wanted >= 0 && data.wanted <= 5) entry.wanted = data.wanted;
    entry.moved = true;
    socket.to(WORLD_ROOM).emit('player_moved', publicEntry(entry));
  });

  socket.on('save_state', async (data) => {
    const entry = online.get(socket.id);
    if (!entry) return;
    const clean = sanitizeState(data);
    if (!clean) return;

    entry.state = clean;
    const now = Date.now();
    if (now - entry.lastSave < SAVE_MIN_INTERVAL_MS) return; // flushed on the next save or on disconnect
    entry.lastSave = now;
    await persistEntry(entry);
  });

  socket.on('set_faction', async (data, ack) => {
    const reply = typeof ack === 'function' ? ack : () => {};
    const entry = online.get(socket.id);
    if (!entry) return reply(fail('not_authed', 'Сначала войдите в аккаунт'));
    const faction = data && data.faction;
    if (!FACTIONS.includes(faction)) return reply(fail('invalid_faction', 'Неизвестная фракция'));
    if (faction === entry.faction) return reply({ ok: true, faction });

    const wait = entry.lastFactionSwitch + FACTION_SWITCH_COOLDOWN_MS - Date.now();
    if (wait > 0) {
      return reply(fail('faction_cooldown', `Сменить роль можно через ${Math.ceil(wait / 1000)} с`));
    }

    entry.faction = faction;
    entry.lastFactionSwitch = Date.now();
    // A new role starts with a clean slate: police must not keep a "wanted" flag from a previous life.
    entry.wanted = 0;
    if (dbConnected) {
      try {
        await Player.updateOne({ _id: entry.playerId }, { $set: { faction } });
      } catch (err) {
        console.error('Ошибка сохранения фракции:', entry.username, err);
      }
    }
    socket.to(WORLD_ROOM).emit('player_faction', { id: socket.id, faction });
    reply({ ok: true, faction });
  });

  // Appearance: one of the civilian skins (the role uniforms are not selectable). The price is paid client-side like all money.
  socket.on('set_skin', async (data, ack) => {
    const reply = typeof ack === 'function' ? ack : () => {};
    const entry = online.get(socket.id);
    if (!entry) return reply(fail('not_authed', 'Сначала войдите в аккаунт'));
    const skin = data && data.skin;
    if (typeof skin !== 'string' || !SKINS.includes(skin)) return reply(fail('invalid_skin', 'Неизвестный облик'));
    entry.skin = skin;
    if (dbConnected) {
      try {
        await Player.updateOne({ _id: entry.playerId }, { $set: { skin } });
      } catch (err) {
        console.error('Ошибка сохранения облика:', entry.username, err);
      }
    }
    socket.to(WORLD_ROOM).emit('player_skin', { id: socket.id, skin });
    reply({ ok: true, skin });
  });

  // Reported by the client when a job is finished. The payout itself is client-side like all money;
  // the server only counts it for the rankings, with a rate limit and a cap against absurd values.
  socket.on('job_done', async (data) => {
    const entry = online.get(socket.id);
    if (!entry || !data || !JOB_TYPES.includes(data.type)) return;
    const reward = data.reward;
    if (!Number.isInteger(reward) || reward < 0 || reward > JOB_REWARD_MAX) return;
    const now = Date.now();
    if (now - entry.lastJob < JOB_MIN_INTERVAL_MS) return;
    entry.lastJob = now;
    if (dbConnected) {
      try {
        await Player.updateOne({ _id: entry.playerId }, { $inc: { jobsDone: 1 } });
      } catch (err) {
        console.error('Ошибка учёта работы:', entry.username, err);
      }
    }
  });

  socket.on('leaderboard', async (data, ack) => {
    const reply = typeof ack === 'function' ? ack : () => {};
    if (!online.get(socket.id)) return reply(fail('not_authed', 'Сначала войдите в аккаунт'));
    try {
      reply({ ok: true, board: await buildBoard() });
    } catch (err) {
      console.error('Ошибка рейтинга:', err);
      reply(fail('board_failed', 'Не удалось загрузить рейтинг'));
    }
  });

  socket.on('arrest', (data) => {
    const entry = online.get(socket.id);
    if (!entry || entry.faction !== 'police') return;
    const now = Date.now();
    if (now - entry.lastArrest < ARREST_COOLDOWN_MS) return;
    const target = data && typeof data.targetId === 'string' ? online.get(data.targetId) : null;
    if (!target || target === entry) return;

    if (target.wanted <= 0) {
      return socket.emit('error_message', { code: 'arrest_not_wanted', message: 'Этот игрок не в розыске' });
    }
    const dist = Math.hypot(target.position.x - entry.position.x, target.position.z - entry.position.z);
    if (dist > ARREST_RANGE) {
      return socket.emit('error_message', { code: 'arrest_far', message: 'Подойдите ближе' });
    }
    // Stops two accounts from farming rewards off each other.
    if (now - target.arrestedAt < ARRESTED_PROTECTION_MS) return;

    const reward = ARREST_REWARD_PER_STAR * target.wanted;
    entry.lastArrest = now;
    if (dbConnected) {
      Player.updateOne({ _id: entry.playerId }, { $inc: { arrests: 1 } }).catch((err) => console.error('Ошибка учёта ареста:', err));
    }
    target.arrestedAt = now;
    target.wanted = 0;

    io.to(target.id).emit('arrested', { by: entry.username, fine: reward });
    socket.emit('arrest_ok', { target: target.username, reward });
    io.to(WORLD_ROOM).emit('chat_message', {
      channel: 'global',
      from: 'Полиция',
      text: `${entry.username} задержал игрока ${target.username}`
    });
  });

  socket.on('chat', (data) => {
    const entry = online.get(socket.id);
    if (!entry) return;
    if (!chatLimiter.take(socket.id)) {
      return socket.emit('error_message', { code: 'chat_rate', message: 'Слишком часто, подождите' });
    }

    const gm = /^\/gang(?:\s+(\S+))?(?:\s+(\S+))?\s*$/iu.exec(data && typeof data.text === 'string' ? data.text.trim() : '');
    if (gm) {
      handleGangCommand(socket, entry, (gm[1] || '').toLowerCase(), gm[2] || '').catch((err) => console.error('gang:', err));
      return;
    }

    const parsed = parseChat(data && data.text, data && data.channel);
    if (parsed.ignore) return;
    if (parsed.error) return socket.emit('error_message', { code: 'chat_command', message: parsed.error });

    const message = { channel: parsed.channel, from: entry.username, text: parsed.text };
    if (parsed.channel === 'gang') {
      if (!entry.gang) return sysMessage(socket, 'Вы не в банде. /gang create Название');
      for (const [sid, other] of online) if (other.gang === entry.gang) io.to(sid).emit('chat_message', message);
      return;
    }
    if (parsed.channel === 'global') {
      io.to(WORLD_ROOM).emit('chat_message', message);
      return;
    }

    for (const [sid, other] of online) {
      const dx = other.position.x - entry.position.x;
      const dz = other.position.z - entry.position.z;
      if (Math.hypot(dx, dz) <= LOCAL_CHAT_RADIUS) io.to(sid).emit('chat_message', message);
    }
  });

  socket.on('disconnect', () => {
    const entry = online.get(socket.id);
    online.delete(socket.id);
    chatLimiter.reset(socket.id);
    if (!entry) return;
    persistEntry(entry);
    socket.to(WORLD_ROOM).emit('player_left', { id: socket.id, username: entry.username });
    console.log('Игрок отключился:', entry.username);
  });
});

// Render sends SIGTERM on every deploy: flush progress before the process goes away.
async function shutdown() {
  try {
    await Promise.all(Array.from(online.values()).map(persistEntry));
  } finally {
    process.exit(0);
  }
}
process.on('SIGTERM', shutdown);
process.on('SIGINT', shutdown);

server.listen(PORT, () => {
  console.log(`Сервер запущен на порту ${PORT}`);
});
