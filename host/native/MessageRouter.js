// This allow-list is deliberately separate from the transport and HTTP routes.
export function createMessageRouter({ ready, hotkeys, policy, translate, cancel, recording, log }) {
  return message => {
    if (!message || typeof message !== 'object' || Array.isArray(message)) return
    switch (message.type) {
      case 'ready': ready(message); break
      case 'hotkey-status':
      case 'hotkey-captured': hotkeys.receive(message); break
      case 'selection-policy': policy.receive(message); break
      case 'translate': void translate(message); break
      case 'cancel': if (typeof message.id === 'string') cancel(message.id); break
      case 'recording-state': recording(message.state !== 'Finished'); break
      case 'suspended': log.info('helper suspended=' + (message.suspended === true)); break
      case 'log':
        if (typeof message.message === 'string') {
          const level = ['debug', 'info', 'warn', 'error'].includes(message.level) ? message.level : 'info'
          log[level]('[helper] ' + message.message.replace(/[\r\n]/g, ' ').slice(0, 500))
        }
        break
      default: log.debug('ignored unknown helper message')
    }
  }
}
