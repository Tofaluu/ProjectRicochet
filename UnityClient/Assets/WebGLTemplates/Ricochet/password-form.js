window.ricochetPassword = (() => {
  let dialog, form, email, password, code, status, submit, renderKey, send;

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  function addField(label, name, type, autocomplete, maxLength) {
    const row = element('label', 'rc-password-field', label);
    const input = element('input');
    Object.assign(input, { name, type, autocomplete, maxLength, required: true });
    row.append(input);
    form.append(row);
    return input;
  }

  function addButton(label, className, action) {
    const button = element('button', className, label);
    button.type = action === 'submit' ? 'submit' : 'button';
    if (action !== 'submit') button.addEventListener('click', () => send({ action, email: email.value }));
    return button;
  }

  function build(view) {
    if (!dialog) {
      dialog = element('dialog', 'rc-card rc-password');
      dialog.setAttribute('aria-labelledby', 'rc-password-title');
      dialog.addEventListener('cancel', event => {
        event.preventDefault();
        if (!submit.disabled) send({ action: 'close' });
      });
      document.body.append(dialog);
    }

    const title = element('h2', 'rc-title', view.title);
    title.id = 'rc-password-title';
    form = element('form', 'rc-password-form');
    form.addEventListener('submit', event => {
      event.preventDefault();
      if (!submit.disabled)
        send({ action: 'submit', email: email.value, code: code?.value, password: password?.value });
    });
    const note = element('p', 'rc-body', view.note);
    note.hidden = !view.note;
    email = addField('Email', 'username', 'email', 'username', 254);
    email.value = view.email || '';
    email.readOnly = view.code;
    email.autocapitalize = 'none';
    email.spellcheck = false;
    code = view.code ? addField('Email code', 'code', 'text', 'one-time-code', 8) : null;
    if (code) {
      code.inputMode = 'numeric';
      code.pattern = '[0-9]{8}';
    }
    password = view.showPassword
      ? addField(view.signIn ? 'Password' : 'New password', 'password', 'password',
        view.signIn ? 'current-password' : 'new-password', 256)
      : null;
    if (password && !view.signIn) password.minLength = view.minimumPasswordLength ?? 15;

    status = element('p', 'rc-password-status');
    status.setAttribute('role', 'status');
    const actions = element('div', 'rc-password-actions');
    submit = addButton(view.submit, 'rc-btn rc-btn--primary', 'submit');
    actions.append(submit, addButton('Cancel', 'rc-btn', 'close'));
    form.append(status, actions);

    const links = element('div', 'rc-password-links');
    if (view.signIn) {
      links.append(addButton('Create account', 'rc-password-link', 'create'),
        addButton('Forgot password?', 'rc-password-link', 'reset'));
    } else if (view.mode !== 'link' || view.code) {
      links.append(addButton(view.back, 'rc-password-link', 'back'));
    }
    form.append(links);
    dialog.replaceChildren(title, note, form);
    if (!dialog.open) {
      dialog.showModal();
      window.visualViewport?.addEventListener('resize', fitViewport);
      window.visualViewport?.addEventListener('scroll', fitViewport);
      fitViewport();
    }
    (code || email).focus();
  }

  function fitViewport() {
    const viewport = window.visualViewport;
    if (viewport && dialog) {
      dialog.style.setProperty('--rc-visible-height', `${viewport.height}px`);
      dialog.style.setProperty('--rc-visible-top', `${viewport.offsetTop}px`);
    }
  }

  return {
    show(view, callback) {
      send = callback;
      const key = view.mode + ':' + view.code;
      if (!dialog || key !== renderKey) {
        renderKey = key;
        build(view);
      }
      status.textContent = view.status || '';
      form.setAttribute('aria-busy', String(view.busy));
      submit.textContent = view.busy ? 'Please wait…' : view.submit;
      form.querySelectorAll('button').forEach(button => { button.disabled = view.busy; });
      email.readOnly = view.code || view.busy;
      if (password) password.readOnly = view.busy;
      if (code) code.readOnly = view.busy;
    },
    close() {
      if (!dialog) return;
      window.visualViewport?.removeEventListener('resize', fitViewport);
      window.visualViewport?.removeEventListener('scroll', fitViewport);
      if (password) password.value = '';
      if (code) code.value = '';
      dialog.close();
      dialog.remove();
      dialog = form = email = password = code = status = submit = renderKey = send = null;
      document.querySelector('canvas')?.focus();
    }
  };
})();
