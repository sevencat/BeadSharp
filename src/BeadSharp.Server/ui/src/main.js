import { createApp } from 'vue'
import { Quasar, Dark, Dialog, Notify } from 'quasar'

import 'quasar/src/css/index.sass'
import '@quasar/extras/material-icons/material-icons.css'
import './styles/app.scss'

import App from './App.vue'

createApp(App)
  .use(Quasar, {
    plugins: { Dark, Dialog, Notify },
    config: {
      dark: false,
      notify: { position: 'bottom-right', timeout: 2400 }
    }
  })
  .mount('#app')
