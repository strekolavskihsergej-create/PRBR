// Preloaded into the server process (node -r test/stub-db.js index.js): replaces mongoose + the Player model
// with a small in-memory fake that mimics the parts of the API the server uses.
const Module = require('module');
const crypto = require('crypto');

const store = []; // raw documents
const clone = (o) => JSON.parse(JSON.stringify(o));

function defaults(raw) {
  const d = {
    passwordHash: null, passwordSalt: null, tokenHash: null,
    position: { x: 0, y: 0, z: 0 }, hasPosition: false,
    money: 5000, health: 100, armor: 0,
    weapons: { pistol: 0, uzi: 0 }, currentWeapon: 'fist', faction: 'civilian', skin: '', gang: '', gangLower: '', jobsDone: 0, arrests: 0,
    inventory: [], createdAt: new Date().toISOString(), lastLogin: null
  };
  const out = { ...d, ...raw };
  out.position = { ...d.position, ...(raw.position || {}) };
  out.weapons = { ...d.weapons, ...(raw.weapons || {}) };
  return out;
}

function hydrate(raw) {
  const doc = defaults(clone(raw));
  doc._id = { toString: () => raw._id, valueOf: () => raw._id };
  doc.save = async () => {
    const idx = store.findIndex((r) => r._id === raw._id);
    const copy = clone(doc); copy._id = raw._id; delete copy.save;
    store[idx] = copy;
    return doc;
  };
  return doc;
}

function dup(field, value, selfId) {
  if (value === undefined) return false;
  return store.some((r) => r[field] === value && r._id !== selfId);
}

function applySet(raw, set) {
  for (const [k, v] of Object.entries(set)) {
    const parts = k.split('.');
    let t = raw;
    while (parts.length > 1) { const p = parts.shift(); t[p] = t[p] || {}; t = t[p]; }
    t[parts[0]] = clone(v);
  }
}

const idOf = (v) => (v && v.toString ? v.toString() : v);

const Player = {
  async findOne(q) {
    const raw = store.find((r) => Object.entries(q).every(([k, v]) => r[k] === v));
    return raw ? hydrate(raw) : null;
  },
  async findById(id) {
    const raw = store.find((r) => r._id === idOf(id));
    return raw ? hydrate(raw) : null;
  },
  async create(obj) {
    if (dup('username', obj.username) || dup('usernameLower', obj.usernameLower)) {
      throw Object.assign(new Error('E11000 duplicate key'), { code: 11000 });
    }
    const raw = defaults({ ...clone(obj), _id: crypto.randomBytes(12).toString('hex') });
    store.push(raw);
    return hydrate(raw);
  },
  async findOneAndUpdate(q, update) {
    const raw = store.find((r) => r._id === idOf(q._id) && (q.passwordHash === null ? !r.passwordHash : true));
    if (!raw) return null;
    if (update.$set.usernameLower && dup('usernameLower', update.$set.usernameLower, raw._id)) {
      throw Object.assign(new Error('E11000 duplicate key'), { code: 11000 });
    }
    applySet(raw, update.$set);
    return hydrate(raw);
  },
  async updateOne(q, update) {
    const raw = store.find((r) => r._id === idOf(q._id));
    if (raw) {
      if (update.$set) applySet(raw, update.$set);
      for (const [k, v] of Object.entries(update.$inc || {})) raw[k] = (raw[k] || 0) + v;
    }
    return { acknowledged: true };
  },
  async countDocuments(q) {
    return store.filter((r) => Object.entries(q).every(([k, v]) => r[k] === v)).length;
  },
  // Just enough of Query: find(filter with $gt).sort().limit().select(), awaitable.
  find(q = {}) {
    let docs = store
      .map((r) => defaults(clone(r)))
      .filter((r) => Object.entries(q).every(([k, v]) => (v && v.$gt !== undefined ? r[k] > v.$gt : r[k] === v)));
    const query = {
      sort(spec) {
        const [[k, dir]] = Object.entries(spec);
        docs = docs.sort((a, b) => (a[k] - b[k]) * dir);
        return query;
      },
      limit(n) { docs = docs.slice(0, n); return query; },
      select() { return query; },
      then(res, rej) { return Promise.resolve(docs).then(res, rej); }
    };
    return query;
  }
};

if (process.env.SEED_LEGACY) {
  store.push({ _id: 'legacy-id-1', username: 'Legacy1', money: 1000, position: { x: 1, y: 2, z: 3 }, inventory: [] });
}

const fakeMongoose = { connect: async () => {} };
const origLoad = Module._load;
Module._load = function (request, parent, isMain) {
  if (request === 'mongoose') return fakeMongoose;
  if (/models[\\/]Player$/.test(request)) return Player;
  return origLoad.call(this, request, parent, isMain);
};
