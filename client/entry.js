import { name as PACKAGE_NAME } from '../package.json'
import { ConfigPage } from './ConfigPage.js'
import { MESSAGES } from './i18n.js'
import { connectDesktop } from './services/desktop.js'

export const plugin = {
  inject: ['slots', 'locale'],
  apply(ctx) {
    const dictionaries = { zh: MESSAGES['zh-CN'], en: MESSAGES['en-US'] }
    ctx.effect(() => ctx.locale.register(PACKAGE_NAME, dictionaries), 'dsh-screenkit: dictionaries')
    connectDesktop(ctx)
    ctx.inject(['configForms', 'slots'], (scope) => {
      const form = scope.configForms.get(PACKAGE_NAME)
      scope.effect(
        () => scope.configForms.whileServed([PACKAGE_NAME], () => scope.slots.inject('plugins.bundle.config', () => scope.slots.register({
          name: 'plugins.bundle.config',
          key: PACKAGE_NAME,
          locale: PACKAGE_NAME,
          inject: () => ({ configForm: form }),
        }, ConfigPage))),
        'dsh-screenkit: settings page',
      )
    })
  },
}
