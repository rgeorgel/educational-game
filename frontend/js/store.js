// Estado global mínimo com padrão observer.

const PROFILE_KEY = "edugame.profileId";
const RETURN_KEY = "edugame.returnTo";

function readStorage(key) {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

function writeStorage(key, value) {
  try {
    if (value === null) localStorage.removeItem(key);
    else localStorage.setItem(key, value);
  } catch {
    /* modo privado ou armazenamento bloqueado: segue sem lembrar */
  }
}

const state = {
  /** { email, profiles: [...] } ou null se não logado */
  me: null,
  /** perfil escolhido ("quem vai jogar?") */
  profileId: readStorage(PROFILE_KEY),
};

const subscribers = new Set();

export const store = {
  get state() {
    return state;
  },

  subscribe(fn) {
    subscribers.add(fn);
    return () => subscribers.delete(fn);
  },

  setMe(me) {
    state.me = me;
    if (me && state.profileId && !me.profiles.some((p) => p.id === state.profileId)) this.setProfile(null);
    autoPickProfile();
    notify();
  },

  setProfile(id) {
    state.profileId = id;
    writeStorage(PROFILE_KEY, id);
    notify();
  },

  get profile() {
    return state.me?.profiles.find((p) => p.id === state.profileId) ?? null;
  },

  addProfile(profile) {
    state.me.profiles.push(profile);
    notify();
  },

  updateProfile(profile) {
    state.me.profiles = state.me.profiles.map((p) => (p.id === profile.id ? profile : p));
    notify();
  },

  removeProfile(id) {
    state.me.profiles = state.me.profiles.filter((p) => p.id !== id);
    if (state.profileId === id) this.setProfile(null);
    autoPickProfile();
    notify();
  },

  /** Página para onde voltar depois de entrar na conta (ex.: o link de um desafio). */
  setReturnTo(path) {
    try {
      if (path) sessionStorage.setItem(RETURN_KEY, path);
      else sessionStorage.removeItem(RETURN_KEY);
    } catch {
      /* armazenamento bloqueado: depois de entrar, vai para o início */
    }
  },

  /** Lê e esquece a página de volta (só vale uma vez). */
  takeReturnTo() {
    let path = null;
    try {
      path = sessionStorage.getItem(RETURN_KEY);
      sessionStorage.removeItem(RETURN_KEY);
    } catch {
      /* idem */
    }
    return path?.startsWith("/") ? path : null;
  },

  signOut() {
    state.me = null;
    this.setProfile(null);
  },
};

/** A conta é de quem joga: com um perfil só, ele já fica escolhido (sem a tela "Quem vai jogar?"). */
function autoPickProfile() {
  const profiles = state.me?.profiles ?? [];
  if (!state.profileId && profiles.length === 1) {
    state.profileId = profiles[0].id;
    writeStorage(PROFILE_KEY, state.profileId);
  }
}

function notify() {
  subscribers.forEach((fn) => fn(state));
}
