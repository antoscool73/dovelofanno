// Sito dovelofanno.it (docs/sito.md): home e pagine di installazione come pagine Astro scritte a mano, Guida Operativa
// (il manuale) con Starlight in /manuale/: l'indirizzo resta quello, cambia solo il nome (08/12/2026). Pubblicato con Cloudflare Pages (cartella principale site, comando npm ci && npm run build, uscita dist).
import { defineConfig } from 'astro/config';
import starlight from '@astrojs/starlight';
import sitemap from '@astrojs/sitemap';

export default defineConfig({
  site: 'https://dovelofanno.it',
  trailingSlash: 'always',
  build: { format: 'directory' },
  // la compressione toglie gli a capo accanto ai tag in riga e attacca le parole («scrivi a <code>…» → «scrivi a…»)
  compressHTML: false,
  // Content-Security-Policy: niente security.csp di Astro, che improntava solo gli script elaborati da lui e non quelli
  // is:inline di Starlight (tema, menu), bloccandoli (prova nel browser del 27/11/2026). La calcola
  // tools/csp-headers.mjs dopo la compilazione, dalle pagine vere, e la scrive nell'intestazione HTTP di /manuale/*.
  integrations: [
    sitemap(),
    starlight({
      title: 'DoveLoFanno',
      description: 'Guida Operativa di DoveLoFanno: cosa guardare stasera tra guida TV, streaming e registrazioni.',
      // logo come nella home e nella beta: icona 36 px e «Dove<span>Lo</span>Fanno» (src/components/SiteTitle.astro)
      components: {
        SiteTitle: './src/components/SiteTitle.astro',
        Footer: './src/components/Footer.astro',
        ThemeSelect: './src/components/StarlightTema.astro', // stesso menu del tema del resto del sito (09/12/2026)
      },
      favicon: '/favicon.svg',
      defaultLocale: 'root',
      locales: { root: { label: 'Italiano', lang: 'it' } },
      customCss: ['./src/styles/dlf.css'],
      disable404Route: true, // la 404 è src/pages/404.astro, nello stile del sito
      // Cloudflare Web Analytics, come src/components/Beacon.astro (CSP in tools/csp-headers.mjs)
      head: [{
        tag: 'script',
        attrs: {
          defer: true,
          src: 'https://static.cloudflareinsights.com/beacon.min.js',
          'data-cf-beacon': '{"token": "3d596c3f34ee4e8a8c5b744cae461f15"}',
        },
      }],
      lastUpdated: false,
      pagination: true,
      tableOfContents: { minHeadingLevel: 2, maxHeadingLevel: 3 },
      expressiveCode: { themes: ['github-dark', 'github-light'] },
      sidebar: [
        { label: 'Guida Operativa', link: '/manuale/' },
        { label: 'Introduzione', items: [{ autogenerate: { directory: 'manuale/introduzione' } }] },
        { label: 'Primi passi', items: [{ autogenerate: { directory: 'manuale/primi-passi' } }] },
        { label: 'Come si fa', items: [{ autogenerate: { directory: 'manuale/come-si-fa' } }] },
        { label: 'Installa', link: '/installa/' },
      ],
    }),
  ],
});
