import { Link, type LinkProps } from 'react-router'

import { buttonClasses, type ButtonVariant } from './buttonClasses'

export interface ButtonLinkProps extends LinkProps {
  variant?: ButtonVariant
}

export function ButtonLink({ variant = 'primary', className, ...props }: ButtonLinkProps) {
  return <Link className={buttonClasses(variant, className)} {...props} />
}
