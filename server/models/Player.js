const mongoose = require('mongoose');

const playerSchema = new mongoose.Schema({
  username: { type: String, required: true, unique: true },
  // Case-insensitive identity; absent on legacy (passwordless) documents until they are claimed.
  usernameLower: { type: String, unique: true, sparse: true },
  passwordHash: { type: String, default: null },
  passwordSalt: { type: String, default: null },
  tokenHash: { type: String, default: null },
  position: {
    x: { type: Number, default: 0 },
    y: { type: Number, default: 0 },
    z: { type: Number, default: 0 }
  },
  hasPosition: { type: Boolean, default: false },
  money: { type: Number, default: 5000 },
  health: { type: Number, default: 100 },
  armor: { type: Number, default: 0 },
  weapons: {
    pistol: { type: Number, default: 0 },
    uzi: { type: Number, default: 0 }
  },
  currentWeapon: { type: String, default: 'fist' },
  faction: { type: String, default: 'civilian' },
  skin: { type: String, default: '' },
  gang: { type: String, default: '' },
  gangLower: { type: String, default: '', index: true },
  jobsDone: { type: Number, default: 0 },
  arrests: { type: Number, default: 0 },
  inventory: { type: Array, default: [] },
  createdAt: { type: Date, default: Date.now },
  lastLogin: { type: Date, default: null }
});

const Player = mongoose.model('Player', playerSchema);

module.exports = Player;
