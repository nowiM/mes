import { useEffect, useRef } from 'react';
import type { Theme } from '../lib/theme';
import type { Plant, PlantView, PressState } from '../scene/plant';

interface PlantSceneProps {
  view: PlantView;
  theme: Theme;
  state: PressState;
  progress: number;
  spm: number;
  onAnchor?: (x: number, y: number) => void;
}

/** 3D plant. Decorative duplicate of on-page data: without WebGL the page works the same, only without the model. */
export default function PlantScene({ view, theme, state, progress, spm, onAnchor }: PlantSceneProps) {
  const host = useRef<HTMLDivElement>(null);
  const plant = useRef<Plant | null>(null);
  const input = useRef({ theme, state, progress, spm });
  const anchor = useRef(onAnchor);
  input.current = { theme, state, progress, spm };
  anchor.current = onAnchor;

  useEffect(() => {
    if (typeof WebGL2RenderingContext === 'undefined' || !host.current) return;
    // A disposed WebGL context cannot be reused, so every mount gets its own canvas.
    const canvas = document.createElement('canvas');
    host.current.appendChild(canvas);
    let alive = true;
    import('../scene/plant')
      .then(({ createPlant }) => {
        if (!alive) return;
        plant.current = createPlant(canvas, { view, onAnchor: (x, y) => anchor.current?.(x, y) });
        plant.current.update(input.current);
        canvas.dataset.ready = 'true';
      })
      .catch(() => canvas.remove()); // no usable GPU
    return () => {
      alive = false;
      plant.current?.dispose();
      plant.current = null;
      canvas.remove();
    };
  }, [view]);

  useEffect(() => {
    plant.current?.update({ theme, state, progress, spm });
  }, [theme, state, progress, spm]);

  return <div ref={host} className="plant" aria-hidden="true" />;
}
