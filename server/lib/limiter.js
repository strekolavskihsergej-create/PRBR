// Sliding-window counter keyed by an arbitrary string (IP, socket id...).
function createLimiter({ max, windowMs }) {
  const hits = new Map(); // key -> number[] of timestamps

  function prune(key, now) {
    const list = (hits.get(key) || []).filter((t) => now - t < windowMs);
    if (list.length) hits.set(key, list);
    else hits.delete(key);
    return list;
  }

  const timer = setInterval(() => {
    const now = Date.now();
    for (const key of hits.keys()) prune(key, now);
  }, windowMs);
  timer.unref();

  return {
    isBlocked(key) {
      return prune(key, Date.now()).length >= max;
    },
    record(key) {
      const now = Date.now();
      const list = prune(key, now);
      list.push(now);
      hits.set(key, list);
    },
    // Records a hit and reports whether it was within the limit.
    take(key) {
      if (this.isBlocked(key)) return false;
      this.record(key);
      return true;
    },
    reset(key) {
      hits.delete(key);
    }
  };
}

module.exports = { createLimiter };
