import { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, View } from 'react-native';
import { WebView } from 'react-native-webview';
import * as ScreenOrientation from 'expo-screen-orientation';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { DEFAULT_GAME_URL } from '@/constants/server';

export default function GameScreen() {
  const insets = useSafeAreaInsets();
  const [loading, setLoading] = useState(true);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const webviewRef = useRef<WebView>(null);

  useEffect(() => {
    const lock = async () => {
      try {
        await ScreenOrientation.unlockAsync();
      } catch {}
    };
    lock();
  }, []);

  const retry = () => {
    setFailed(false);
    setLoading(true);
    setAttempt((n) => n + 1);
  };

  return (
    <View style={[styles.root, { paddingTop: insets.top }]}>
      <WebView
        ref={webviewRef}
        key={attempt}
        source={{ uri: DEFAULT_GAME_URL }}
        style={styles.web}
        originWhitelist={['*']}
        javaScriptEnabled
        domStorageEnabled
        cacheEnabled
        allowsInlineMediaPlayback
        mediaPlaybackRequiresUserAction={false}
        setSupportMultipleWindows={false}
        androidLayerType="hardware"
        overScrollMode="never"
        bounces={false}
        scrollEnabled={false}
        startInLoadingState={false}
        onLoadEnd={() => setLoading(false)}
        onError={() => { setLoading(false); setFailed(true); }}
        onHttpError={() => { setLoading(false); setFailed(true); }}
        // Allow full-screen interactions
        allowsFullscreenVideo
        // Мобильный UserAgent чтобы игра определила мобильное устройство
        applicationNameForUserAgent="BlackRussia/1.0"
      />

      {loading && !failed && (
        <View style={styles.overlay} pointerEvents="none">
          <ActivityIndicator color="#2a7fff" size="large" />
          <Text style={styles.loadText}>Загружаем Black Russia…</Text>
          <Text style={styles.hintText}>
            Первый запуск может занять до минуты — сервер просыпается
          </Text>
        </View>
      )}

      {failed && (
        <View style={styles.overlay}>
          <Text style={styles.loadText}>Не удалось загрузить игру</Text>
          <Pressable onPress={retry} style={({ pressed }) => [styles.retryBtn, { opacity: pressed ? 0.7 : 1 }]}>
            <Text style={styles.retryText}>Попробовать снова</Text>
          </Pressable>
        </View>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  root: {
    flex: 1,
    backgroundColor: '#08090d',
  },
  web: {
    flex: 1,
    backgroundColor: '#08090d',
  },
  overlay: {
    ...StyleSheet.absoluteFillObject,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(8,9,13,0.92)',
    gap: 12,
    paddingHorizontal: 32,
  },
  loadText: {
    color: '#fff',
    fontSize: 16,
    fontWeight: '600',
    textAlign: 'center',
  },
  hintText: {
    color: '#888',
    fontSize: 12,
    textAlign: 'center',
  },
  retryBtn: {
    marginTop: 8,
    paddingHorizontal: 24,
    paddingVertical: 12,
    borderRadius: 12,
    backgroundColor: '#2a7fff',
  },
  retryText: {
    color: '#fff',
    fontWeight: '600',
    fontSize: 15,
  },
});
